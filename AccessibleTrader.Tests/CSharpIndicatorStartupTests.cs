using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.Services.Input;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Models;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json.Linq;
using NSubstitute;

namespace AccessibleTrader.Tests;

public class CSharpIndicatorStartupTests
{
    private sealed class FakeIndicator : ICustomIndicator
    {
        public string Id => "START_ONE";
        public string DisplayName => "Start One";
        public string[] ComponentNames => new[] { "Value" };
        public ComponentDisplayType[] DisplayTypes => new[] { ComponentDisplayType.Line };
        public Dictionary<string, double> DefaultParameters => new();
        public double[][] Calculate(ReadOnlySpan<Ohlcv> data, Dictionary<string, double> parameters)
            => new[] { new double[data.Length] };
    }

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

    [Fact]
    public async Task Startup_LoadsSavedCSharpIndicators()
    {
        var settings = new DictSettings();
        settings.SetSetting("scripts.custom", JToken.FromObject(new List<CustomScript>
        {
            new("START_ONE", "Start One", "class X {}", true),
        }));
        var scripting = Substitute.For<IRoslynScriptingService>();
        scripting.CompileIndicatorAsync(Arg.Any<string>())
            .Returns(Task.FromResult(new CompileResult(true, new FakeIndicator(), Array.Empty<string>())));
        var custom = new CustomIndicatorRegistry();
        var runtime = new RuntimeIndicatorRegistry();
        var library = new CSharpIndicatorLibrary(settings, scripting, custom, runtime);

        var services = new ServiceCollection();
        services.AddSingleton<IDataService>(Substitute.For<IDataService>());
        services.AddSingleton<IPluginLoaderService>(Substitute.For<IPluginLoaderService>());
        services.AddSingleton<IIndicatorService>(Substitute.For<IIndicatorService>());
        services.AddSingleton<IDataOrchestrationService>(Substitute.For<IDataOrchestrationService>());
        services.AddSingleton<IInputRouter>(Substitute.For<IInputRouter>());
        services.AddSingleton<IChartCommandManager>(Substitute.For<IChartCommandManager>());
        services.AddSingleton<IHistoryBufferCoordinator>(Substitute.For<IHistoryBufferCoordinator>());
        services.AddSingleton<IAccessibilityFeedbackCoordinator>(Substitute.For<IAccessibilityFeedbackCoordinator>());
        services.AddSingleton<IWorkspaceInitializer>(Substitute.For<IWorkspaceInitializer>());
        services.AddSingleton<IEventBus>(new SpyEventBus());
        services.AddSingleton<IWorkspaceStore>(new MockWorkspaceStore());
        services.AddSingleton(new DemoPolicy(HostMode.Full));
        services.AddSingleton(library);

        var startup = new AppStartupService(services.BuildServiceProvider(),
            NullLogger<AppStartupService>.Instance);
        await startup.InitializeAsync();

        Assert.True(custom.TryGet("START_ONE", out var loaded));
        Assert.NotNull(loaded);
    }

    [Fact]
    public async Task Startup_DoesNotRunCodeTheUserNeverRan_AndSaveMarksItRunnable()
    {
        var settings = new DictSettings();
        settings.SetSetting("scripts.custom", JToken.FromObject(new List<CustomScript>
        {
            new("START_ONE", "Start One", "class X {}", false),
        }));
        var scripting = Substitute.For<IRoslynScriptingService>();
        scripting.CompileIndicatorAsync(Arg.Any<string>())
            .Returns(Task.FromResult(new CompileResult(true, new FakeIndicator(), Array.Empty<string>())));
        var bus = new SpyEventBus();
        var custom = new CustomIndicatorRegistry();
        var library = new CSharpIndicatorLibrary(settings, scripting, custom, new RuntimeIndicatorRegistry(), bus);

        var failed = await library.LoadAtStartupAsync();

        await scripting.DidNotReceive().CompileIndicatorAsync(Arg.Any<string>());
        Assert.False(custom.TryGet("START_ONE", out _));
        Assert.Single(failed);
        Assert.Equal(CSharpIndicatorLibrary.NotRunYetReason, library.Find("START_ONE")!.LoadError);
        Assert.True(library.TryGetNotRunning("START_ONE", out var reason));
        Assert.Contains("press Save to run it", reason);
        Assert.Empty(bus.Log.OfType<FeedbackRequestEvent>());

        var saved = await library.SaveAsync("START_ONE", "class X {}");
        Assert.True(saved.Ok);
        var stored = settings.GetSetting("scripts.custom")!.ToObject<List<CustomScript>>()!;
        Assert.True(Assert.Single(stored).IsEnabled);
    }
}
