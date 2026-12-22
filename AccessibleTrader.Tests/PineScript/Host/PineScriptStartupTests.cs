using AccessibleTrader.Core.Models;
using AccessibleTrader.Core.PineScript.Host;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Accessibility;
using AccessibleTrader.Core.Services.Indicators;
using AccessibleTrader.Core.Services.Input;
using AccessibleTrader.Core.Services.Workspace;
using AccessibleTrader.Sdk.Interfaces;
using AccessibleTrader.Sdk.Plugins;
using AccessibleTrader.Tests.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AccessibleTrader.Tests.PineScript.Host;

// D7: a restored series must find its script, so the saved scripts are registered before the
// session resumes; and a script that no longer loads is said after the speech pipeline listens.
[Collection(nameof(SpeechClockSettingsTests))]
public class PineScriptStartupTests
{
    private const string Good = """
        //@version=6
        indicator("Startup check")
        plot(close, "c")
        """;

    private const string Broken = """
        //@version=6
        indicator("Broken")
        plot(nosuch, "c")
        """;

    private sealed class Paths : IPlatformPathService
    {
        public Paths(string root) { AppDataDirectory = root; CacheDirectory = root; }
        public string AppDataDirectory { get; }
        public string CacheDirectory { get; }
    }

    [Fact]
    public async Task Saved_scripts_are_registered_before_the_session_resumes_and_failures_are_heard()
    {
        string dir = TestTemp.NewDir("att-pine-startup-");
        var setup = new PineScriptLibrary(new PineScriptStore(new Paths(dir)), new RuntimeIndicatorRegistry());
        string code = setup.Add(Good).Entry!.Code;
        var t = DateTime.UtcNow;
        var store = new PineScriptStore(new Paths(dir));
        store.Save(store.Load().Append(new PineScriptRecord("DEAD0001", "Old one", Broken, t, t)).ToList());

        var bus = new SpyEventBus();
        var registry = new RuntimeIndicatorRegistry();
        bool? registeredAtResume = null;
        int? speechReadyAt = null;
        var autosave = Substitute.For<ISessionAutosaveService>();
        autosave.TryResumeAtStartup().Returns(_ =>
        {
            registeredAtResume = registry.TryGet(code, out IIndicatorProvider? _);
            return false;
        });

        var services = new ServiceCollection();
        services.AddSingleton<IDataService>(Substitute.For<IDataService>());
        services.AddSingleton<IPluginLoaderService>(Substitute.For<IPluginLoaderService>());
        services.AddSingleton<IIndicatorService>(Substitute.For<IIndicatorService>());
        services.AddSingleton<IDataOrchestrationService>(Substitute.For<IDataOrchestrationService>());
        services.AddSingleton<IInputRouter>(Substitute.For<IInputRouter>());
        services.AddSingleton<IChartCommandManager>(Substitute.For<IChartCommandManager>());
        services.AddSingleton<IHistoryBufferCoordinator>(Substitute.For<IHistoryBufferCoordinator>());
        services.AddSingleton<IAccessibilityFeedbackCoordinator>(_ =>
        {
            speechReadyAt = bus.Log.Count;
            return Substitute.For<IAccessibilityFeedbackCoordinator>();
        });
        services.AddSingleton<IWorkspaceInitializer>(Substitute.For<IWorkspaceInitializer>());
        services.AddSingleton<IEventBus>(bus);
        services.AddSingleton<IWorkspaceStore>(new MockWorkspaceStore());
        services.AddSingleton(autosave);
        services.AddSingleton<IRuntimeIndicatorRegistry>(registry);
        services.AddSingleton(new PineScriptStore(new Paths(dir)));
        services.AddSingleton(sp => new PineScriptLibrary(
            sp.GetRequiredService<PineScriptStore>(), registry, bus));

        await new AppStartupService(services.BuildServiceProvider(), NullLogger<AppStartupService>.Instance)
            .InitializeAsync();

        Assert.True(registeredAtResume, "the session resumed before the saved Pine scripts were registered");
        int said = bus.Log.FindIndex(e => e is FeedbackRequestEvent f && f.Message!.StartsWith("Old one is not running"));
        Assert.True(said >= 0, "a script that no longer loads was not said at startup");
        Assert.True(said >= speechReadyAt, "the not-running sentence was published before speech was listening");
    }

    [Fact]
    public void Both_heads_register_the_library_with_the_registrys_lifetime()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "AccessibleTrader.slnx"))) root = Path.GetDirectoryName(root)!;
        string web = File.ReadAllText(Path.Combine(root, "AccessibleTrader.WebHost/ServiceCollectionExtensions.cs"));
        string desktop = File.ReadAllText(Path.Combine(root, "AccessibleTrader.BlazorClient/ServiceCollectionExtensions.cs"));
        Assert.Contains("AddScoped<AccessibleTrader.Core.PineScript.Host.PineScriptStore>", web);
        Assert.Contains("AddScoped<AccessibleTrader.Core.PineScript.Host.PineScriptLibrary>", web);
        Assert.Contains("AddSingleton<AccessibleTrader.Core.PineScript.Host.PineScriptStore>", desktop);
        Assert.Contains("AddSingleton<AccessibleTrader.Core.PineScript.Host.PineScriptLibrary>", desktop);
    }
}
