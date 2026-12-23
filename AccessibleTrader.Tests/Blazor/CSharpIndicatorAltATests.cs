using System.Collections.Immutable;
using AccessibleTrader.BlazorClient.Components;
using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AccessibleTrader.Tests.Blazor;

[Collection("ScriptWorker")]
public class CSharpIndicatorAltATests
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

    private sealed class FakeProvider : IIndicatorProvider
    {
        public string Name => "Fake";
        public List<IndicatorMetadata> GetIndicators() => new()
        {
            new IndicatorMetadata { Code = "NEW_ONE", Name = "New One", Category = "Custom" }
        };
        public void Calculate(string code, ReadOnlySpan<Ohlcv> data,
            Dictionary<string, object> parameters, IIndicatorResultBuffer buffer) { }
        public void UpdateLast(string code, ReadOnlySpan<Ohlcv> data,
            Dictionary<string, object> parameters, IIndicatorResultBuffer buffer) { }
        public int GetStabilityWindow(string code, Dictionary<string, object> parameters) => 0;
        public string GetDetailFact(string code, ReadOnlySpan<Ohlcv> data,
            IReadOnlyDictionary<string, double[]> calculatedResults, int index,
            Dictionary<string, object> parameters) => "";
    }

    [Fact]
    public async Task SavedCSharpIndicator_IsInAvailableIndicators()
    {
        var workerPath = ScriptWorkerPath.ResolveIfBuilt();
        if (workerPath is null) return;

        using var h = new BlazorTestHarness();
        var scripting = new RoslynScriptingService(new AccessibleTrader.Core.Services.Scripting.DefaultProcessLauncher(),
            () => workerPath);
        var settings = new DictSettings();
        var custom = new CustomIndicatorRegistry();
        var runtime = new RuntimeIndicatorRegistry();
        var lib = new CSharpIndicatorLibrary(settings, scripting, custom, runtime);
        var save = await lib.SaveAsync(null, EchoCloseSource);
        Assert.True(save.Ok, save.Error);
        try
        {
            var service = new IndicatorService(Array.Empty<IIndicatorProvider>(),
                NullLogger<IndicatorService>.Instance, custom, runtime);
            var available = service.GetAvailableIndicators();
            Assert.Contains(available, m => m.Code == "ECHO_CLOSE" && m.Name == "Echo Close" && m.Category == "Custom");
        }
        finally
        {
            scripting.UnloadScript("ECHO_CLOSE");
        }
    }

    [Fact]
    public async Task Delete_RemovesIndicatorFromRuntimeRegistryAndAvailableList()
    {
        var workerPath = ScriptWorkerPath.ResolveIfBuilt();
        if (workerPath is null) return;

        var scripting = new RoslynScriptingService(new AccessibleTrader.Core.Services.Scripting.DefaultProcessLauncher(),
            () => workerPath);
        var settings = new DictSettings();
        var custom = new CustomIndicatorRegistry();
        var runtime = new RuntimeIndicatorRegistry();
        var lib = new CSharpIndicatorLibrary(settings, scripting, custom, runtime);
        var save = await lib.SaveAsync(null, EchoCloseSource);
        Assert.True(save.Ok, save.Error);
        try
        {
            Assert.True(runtime.TryGet("ECHO_CLOSE", out _));
            Assert.True(lib.Delete(save.Entry!.Id));
            Assert.False(runtime.TryGet("ECHO_CLOSE", out _));
            var service = new IndicatorService(Array.Empty<IIndicatorProvider>(),
                NullLogger<IndicatorService>.Instance, custom, runtime);
            Assert.DoesNotContain(service.GetAvailableIndicators(), m => m.Code == "ECHO_CLOSE");
        }
        finally
        {
            scripting.UnloadScript("ECHO_CLOSE");
        }
    }

    [Fact]
    public void AddIndicatorModal_RebuildsListEveryTimeItOpens()
    {
        using var h = new BlazorTestHarness();
        var runtime = h.Ctx.Services.GetRequiredService<IRuntimeIndicatorRegistry>();
        h.IndicatorService.GetAvailableIndicators()
            .Returns(_ => runtime.All.SelectMany(p => p.GetIndicators()).ToList());
        var cut = h.Ctx.RenderComponent<AddIndicatorModal>();
        runtime.Register(new FakeProvider());

        h.Ctx.Services.GetRequiredService<IEventBus>().Publish(new OpenAddIndicatorEvent());
        cut.WaitForAssertion(() => Assert.Contains("New One", cut.Find("#indicator-name").TextContent));
    }

    [Fact]
    public async Task AddingTheCSharpIndicatorFromAltA_ComputesItsValues()
    {
        var workerPath = ScriptWorkerPath.ResolveIfBuilt();
        if (workerPath is null) return;

        using var h = new BlazorTestHarness();
        var scripting = new RoslynScriptingService(new AccessibleTrader.Core.Services.Scripting.DefaultProcessLauncher(),
            () => workerPath);
        var settings = new DictSettings();
        var custom = new CustomIndicatorRegistry();
        var runtime = new RuntimeIndicatorRegistry();
        var lib = new CSharpIndicatorLibrary(settings, scripting, custom, runtime);
        var save = await lib.SaveAsync(null, EchoCloseSource);
        Assert.True(save.Ok, save.Error);
        try
        {
            var indicatorService = new IndicatorService(Array.Empty<IIndicatorProvider>(),
                NullLogger<IndicatorService>.Instance, custom, runtime);
            h.Ctx.Services.GetRequiredService<IIndicatorService>().GetAvailableIndicators()
                .Returns(_ => indicatorService.GetAvailableIndicators());
            var cut = h.OpenModal<AddIndicatorModal>(b => b.Publish(new OpenAddIndicatorEvent()));
            cut.WaitForAssertion(() => Assert.Contains("Echo Close", cut.Find("#indicator-name").TextContent));
            cut.Find("#indicator-name").Change("ECHO_CLOSE");
            await cut.InvokeAsync(() => cut.Find("button[aria-label='Add selected indicator to chart']").Click());

            h.SeriesManager.Received().RegisterSeriesFromMetadata(
                Arg.Is<IndicatorMetadata>(m => m.Code == "ECHO_CLOSE"), Arg.Any<Dictionary<string, object>?>());

            var engine = new IndicatorEngine(indicatorService, custom, Array.Empty<IIndicatorProvider>(), runtime);
            var bars = new[]
            {
                new Ohlcv(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), 1, 2, 1, 10.5, 1),
                new Ohlcv(new DateTime(2026, 1, 1, 0, 1, 0, DateTimeKind.Utc), 1, 2, 1, 11.5, 1),
            };
            var (results, _) = await engine.CalculateWithBandsAsync("ECHO_CLOSE", bars,
                new Dictionary<string, object>(), CancellationToken.None);
            Assert.Equal(new[] { 10.5, 11.5 }, results["Close"]);
        }
        finally
        {
            scripting.UnloadScript("ECHO_CLOSE");
        }
    }

    private sealed class DictSettings : ISettingsManager
    {
        private readonly Dictionary<string, Newtonsoft.Json.Linq.JToken> _values = new();
        public Newtonsoft.Json.Linq.JToken? GetSetting(string keyPath, Newtonsoft.Json.Linq.JToken? defaultValue = null)
            => _values.TryGetValue(keyPath, out var v) ? v : defaultValue;
        public void SetSetting(string keyPath, Newtonsoft.Json.Linq.JToken value) => _values[keyPath] = value;
        public Newtonsoft.Json.Linq.JObject GetEffectiveSettingsForSeries(string seriesId) => new();
        public void SaveSettings() { }
        public void ResetToDefaults() => _values.Clear();
        public void Reload() { }
    }
}
