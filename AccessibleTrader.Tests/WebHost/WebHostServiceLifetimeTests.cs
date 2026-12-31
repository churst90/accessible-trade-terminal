using AccessibleTrader.BlazorClient.Services;
using AccessibleTrader.Core.Services;
using AccessibleTrader.WebHost;
using Microsoft.Extensions.DependencyInjection;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// Guards the multi-user web-host DI contract (see docs/archive/WEBHOST_MULTI_USER_SCOPING.md).
/// On the public web demo every Blazor circuit is its own DI scope, so per-visitor state
/// services MUST be Scoped — if one is accidentally made Singleton again, one visitor's
/// chart/indicators/navigation leak into everyone else's. These tests fail fast if that
/// regression is reintroduced, and if a captive dependency (Singleton consuming a Scoped
/// service) sneaks in.
/// </summary>
public class WebHostServiceLifetimeTests
{
    private static ServiceLifetime LifetimeOf<T>(IServiceCollection s) =>
        s.Last(d => d.ServiceType == typeof(T)).Lifetime;

    [Fact]
    public void PerUserStateServices_AreScoped()
    {
        var s = new ServiceCollection().AddAccessibleTraderWebHostServices();

        Assert.Equal(ServiceLifetime.Scoped, LifetimeOf<IEventBus>(s));         // per-circuit pub/sub backbone
        Assert.Equal(ServiceLifetime.Scoped, LifetimeOf<IWorkspaceStore>(s));   // the chart state itself
        Assert.Equal(ServiceLifetime.Scoped, LifetimeOf<IMarketOrchestrator>(s));
        Assert.Equal(ServiceLifetime.Scoped, LifetimeOf<IDataManager>(s));
        Assert.Equal(ServiceLifetime.Scoped, LifetimeOf<IDataService>(s));      // per-circuit provider instances
        Assert.Equal(ServiceLifetime.Scoped, LifetimeOf<IIndicatorService>(s));
        Assert.Equal(ServiceLifetime.Scoped, LifetimeOf<GlobalInputService>(s));
        Assert.Equal(ServiceLifetime.Scoped, LifetimeOf<ISpeechManager>(s));
    }

    [Fact]
    public void SharedInfrastructure_StaysSingleton()
    {
        var s = new ServiceCollection().AddAccessibleTraderWebHostServices();

        // Loaded plugin assemblies + trust policy + key store + caches are process-wide;
        // making them per-circuit would reload DLLs per visitor (PluginLoaderService also
        // backs the type cache) or create captive dependencies.
        Assert.Equal(ServiceLifetime.Singleton, LifetimeOf<IPluginLoaderService>(s));
        Assert.Equal(ServiceLifetime.Singleton, LifetimeOf<PluginTrustPolicy>(s));
        Assert.Equal(ServiceLifetime.Singleton, LifetimeOf<IApiKeyService>(s));
        // Which credential each provider was configured with. Singleton even though IDataService
        // is Scoped here: the process-wide PluginHostServices.ApiKeys bridge reads this record to
        // decide what SIGNS, and a per-circuit record would be invisible to it.
        Assert.Equal(ServiceLifetime.Singleton, LifetimeOf<ICredentialInUseRegistry>(s));
    }

    /// <summary>
    /// The process-wide credential bridge must actually BUILD. It is resolved once at startup
    /// (<c>Program.cs</c>) and assigned to a static, so a missing dependency here would be a
    /// startup crash rather than a test failure — and adding a constructor parameter to it is
    /// exactly how that happens.
    /// </summary>
    [Fact]
    public void TheProcessWideCredentialBridgeResolves()
    {
        var services = new ServiceCollection();
        services.AddLogging();          // the real host has both; a bare ServiceCollection has neither
        services.AddDataProtection();   // WebHostSecureStorageService encrypts the key store with it
        services.AddAccessibleTraderWebHostServices();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        Assert.NotNull(provider.GetRequiredService<AccessibleTrader.WebHost.Services.PluginHostApiKeyBridge>());
    }

    /// <summary>
    /// The background tabs' bar source is built WITH the fetcher, so a timeframe the provider
    /// lacks (Bitstamp 1w) is pivoted rather than sent raw and refused. Optional on the
    /// constructor, so a container that cannot supply it would build without it in silence.
    /// </summary>
    [Fact]
    public void MarketFeeds_IsBuiltWithTheTimeframePivotingFetcher()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddSingleton(new DemoPolicy(HostMode.Full));   // Program.cs registers it
        services.AddAccessibleTraderWebHostServices();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var circuit = provider.CreateScope();

        var feeds = circuit.ServiceProvider.GetRequiredService<AccessibleTrader.Core.Services.Workspace.IMarketFeeds>();

        Assert.True(Assert.IsType<AccessibleTrader.Core.Services.Workspace.MarketFeeds>(feeds).PivotsTimeframes);
    }

    /// <summary>
    /// Stage 6b gave the Go bar ten optional dependencies (store, orchestrator, watchlists,
    /// indicators, series, demo, events, event map, formations, candles). Optional on the
    /// constructor, so a container that could not supply one would build the bar without it in
    /// silence and IND, GP, GOTO or FIND would answer "No indicator called ..." for everything.
    /// Only the display zone may stay empty: production reads the F12 setting instead.
    /// </summary>
    [Fact]
    public void TheGoBarIsBuiltWithEveryArgumentDependency()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddSingleton(new DemoPolicy(HostMode.Full));   // Program.cs registers it
        services.AddAccessibleTraderWebHostServices();
        services.AddDesktopAccountSignIn();   // Program.cs adds it in Full mode, so the Go bar can find Settings, Account
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var circuit = provider.CreateScope();

        var bar = circuit.ServiceProvider.GetRequiredService<AccessibleTrader.Core.Services.GoBar.GoBarService>();

        var empty = typeof(AccessibleTrader.Core.Services.GoBar.GoBarService)
            .GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            // _updates: Program.cs registers the updater in Full mode only (the hosted and demo
            // sites have none), so this container rightly builds the Go bar without it.
            .Where(f => !f.FieldType.IsValueType && f.Name != "_displayZone" && f.Name != "_pending" && f.Name != "_updates")
            .Where(f => f.GetValue(bar) == null)
            .Select(f => f.Name)
            .ToList();

        Assert.True(empty.Count == 0, "The Go bar was built without: " + string.Join(", ", empty));
    }

    private sealed class NoBrowser : AccessibleTrader.Core.Services.Account.IBrowserOpener
    {
        public Task<bool> OpenAsync(Uri address) => Task.FromResult(false);
    }

    private sealed class NoListener : AccessibleTrader.Core.Services.Account.ILoopbackReceiver
    {
        private sealed class L : AccessibleTrader.Core.Services.Account.ILoopbackListener
        {
            public int Port => 1;
            public void Dispose() { }
        }
        public AccessibleTrader.Core.Services.Account.ILoopbackListener Listen(AccessibleTrader.Core.Services.Account.LoopbackHandler handler) => new L();
    }

    private sealed class MemorySecrets : ISecureStorageService
    {
        public Task<string?> GetAsync(string key) => Task.FromResult<string?>(null);
        public Task SetAsync(string key, string value) => Task.CompletedTask;
        public void Remove(string key) { }
    }

    /// <summary>
    /// The account sign-in is one object per machine but the event bus is one per browser window, so
    /// a singleton that took the bus would fail scope validation (or speak onto a bus nobody hears).
    /// This resolves it from a real WebHost container with scopes validated, then checks that a line
    /// reaches the window that claimed it, and only that one.
    /// </summary>
    [Fact]
    public async Task TheAccountSignInResolvesWithScopesValidatedAndSpeaksOnOneWindowsBus()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddSingleton(new DemoPolicy(HostMode.Full));
        services.AddAccessibleTraderWebHostServices();
        services.AddDesktopAccountSignIn();
        services.AddSingleton<ISecureStorageService>(new MemorySecrets());   // never the real keyring or files
        services.AddSingleton<AccessibleTrader.Core.Services.Account.IBrowserOpener>(new NoBrowser());   // never a real browser
        services.AddSingleton<AccessibleTrader.Core.Services.Account.ILoopbackReceiver>(new NoListener());
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        var account = provider.GetRequiredService<AccessibleTrader.Core.Services.Account.DeviceSignIn>();
        Assert.False(account.SpeaksDirectly);

        using var one = provider.CreateScope();
        using var two = provider.CreateScope();
        var heardOne = new List<string>();
        var heardTwo = new List<string>();
        var busOne = one.ServiceProvider.GetRequiredService<IEventBus>();
        var busTwo = two.ServiceProvider.GetRequiredService<IEventBus>();
        busOne.Subscribe<AccessibleTrader.Core.Models.FeedbackRequestEvent>(e => { lock (heardOne) heardOne.Add(e.Message ?? ""); });
        busTwo.Subscribe<AccessibleTrader.Core.Models.FeedbackRequestEvent>(e => { lock (heardTwo) heardTwo.Add(e.Message ?? ""); });
        using var speakerOne = account.AttachSpeaker(t => busOne.Publish(new AccessibleTrader.Core.Models.FeedbackRequestEvent(AccessibleTrader.Core.Models.FeedbackType.StateChange, t, false)));
        using var speakerTwo = account.AttachSpeaker(t => busTwo.Publish(new AccessibleTrader.Core.Models.FeedbackRequestEvent(AccessibleTrader.Core.Models.FeedbackType.StateChange, t, false)));

        const string Failed = "Could not open your browser. Use Sign in with a code instead.";
        speakerOne.Claim();
        await account.StartBrowserAsync();
        lock (heardOne) Assert.Contains(Failed, heardOne);
        Assert.Empty(heardTwo);

        int before; lock (heardOne) before = heardOne.Count;
        speakerTwo.Claim();
        await account.StartBrowserAsync();
        lock (heardTwo) Assert.Contains(Failed, heardTwo);
        lock (heardOne) Assert.Equal(before, heardOne.Count);
    }

    private sealed class SevenIndicator : AccessibleTrader.Sdk.Interfaces.ICustomIndicator
    {
        public string Id => "SEVEN";
        public string DisplayName => "Seven";
        public string[] ComponentNames => new[] { "v" };
        public AccessibleTrader.Sdk.Models.ComponentDisplayType[] DisplayTypes => new[] { AccessibleTrader.Sdk.Models.ComponentDisplayType.Line };
        public Dictionary<string, double> DefaultParameters => new();
        public double[][] Calculate(ReadOnlySpan<AccessibleTrader.Sdk.Models.Ohlcv> data, Dictionary<string, double> parameters)
            => new[] { Enumerable.Repeat(7.0, data.Length).ToArray() };
    }

    /// <summary>
    /// The indicator service strategies, background tabs and the backtester compute through is
    /// built WITH the circuit's custom indicators. Optional on the constructor, so a container
    /// that could not supply them would build without them in silence, and every custom
    /// indicator's strategy leaves would be false again.
    /// </summary>
    [Fact]
    public void IndicatorService_ComputesTheCircuitsCustomIndicators()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDataProtection();
        services.AddSingleton(new DemoPolicy(HostMode.Full));   // Program.cs registers it
        services.AddAccessibleTraderWebHostServices();
        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var circuit = provider.CreateScope();
        circuit.ServiceProvider.GetRequiredService<AccessibleTrader.Core.Services.Indicators.ICustomIndicatorRegistry>()
            .Register(new SevenIndicator());

        var results = new Dictionary<string, double[]>();
        var bars = new[] { new AccessibleTrader.Sdk.Models.Ohlcv(new DateTime(2026, 1, 1), 1, 1, 1, 1, 1) };
        circuit.ServiceProvider.GetRequiredService<IIndicatorService>().CalculateIndicator("SEVEN", bars,
            new Dictionary<string, object>(), new AccessibleTrader.Core.Services.Indicators.IndicatorResultBuffer(results, 1));

        Assert.Equal(7.0, Assert.Single(results["v"]));
    }

    [Fact]
    public void TwoCircuits_GetIndependentState()
    {
        using var provider = new ServiceCollection()
            .AddAccessibleTraderWebHostServices()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        using var circuitA = provider.CreateScope();
        using var circuitB = provider.CreateScope();

        var busA  = circuitA.ServiceProvider.GetRequiredService<IEventBus>();
        var busA2 = circuitA.ServiceProvider.GetRequiredService<IEventBus>();
        var busB  = circuitB.ServiceProvider.GetRequiredService<IEventBus>();

        Assert.Same(busA, busA2);   // same circuit → same instance
        Assert.NotSame(busA, busB); // different circuits → independent instances (isolation)
    }
}
