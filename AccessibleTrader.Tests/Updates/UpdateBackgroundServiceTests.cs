using System.Security.Cryptography;
using System.Text;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Updates;
using AccessibleTrader.WebHost.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json.Linq;
using NSubstitute;

namespace AccessibleTrader.Tests.Updates;

/// <summary>
/// The server checks the website at startup and every hour, with the browser open or closed
/// (Cody, 2026-12-24), and never on the website demo or the hosted server.
/// </summary>
public sealed class UpdateBackgroundServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "att-updbg-" + Guid.NewGuid().ToString("N"));
    private static readonly UpdatePackage Server = new(UpdatePackage.KindWebHostWindows, "AccessibleTrader-WebHost-{version}-win-x64.zip");

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (DirectoryNotFoundException) { }
    }

    private sealed class Paths(string root) : IPlatformPathService
    {
        public string AppDataDirectory { get; } = root;
        public string CacheDirectory { get; } = root;
    }

    private sealed class Quiet : IUpdatePresenter
    {
        public Task AnnounceAsync(UpdateOffer offer) => Task.CompletedTask;
        public void Speak(string sentence) { }
        public Task<string> HandOverAsync(UpdateRestartPlan plan) => Task.FromResult("");
    }

    private sealed class Rig : IDisposable
    {
        public readonly FakeUpdateFetcher Site = new();
        public readonly UpdateBackgroundService Service;
        private readonly ServiceProvider _sp;
        private readonly HeadlessSession _session;

        public Rig(string root, HostMode mode, bool? automatic = null)
        {
            Site.Files[UpdateChecker.LatestUri.ToString()] = Encoding.UTF8.GetBytes("""{ "version": "2.18.0", "tag": "v2.18.0" }""");
            var settings = Substitute.For<ISettingsManager>();
            settings.GetSetting(SettingsKeys.CheckForUpdatesAutomatically)
                .Returns(automatic == null ? null : JToken.FromObject(automatic.Value));
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton(settings);
            _sp = services.BuildServiceProvider();
            _session = new HeadlessSession(_sp.GetRequiredService<IServiceScopeFactory>(), NullLogger<HeadlessSession>.Instance);

            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var updates = new UpdateService(Server, new UpdateVersion(2, 18, 0),
                new UpdateChecker(Site, new[] { Convert.ToBase64String(key.ExportSubjectPublicKeyInfo()) }),
                new UpdateInstaller(Site), new UpdateStateStore(new Paths(root)), new Quiet(),
                Path.Combine(root, "app"), Path.Combine(root, "downloads"));
            Service = new UpdateBackgroundService(updates, _session, new DemoPolicy(mode),
                NullLogger<UpdateBackgroundService>.Instance) { BrowserWait = TimeSpan.Zero };
        }

        public bool AskedTheSite => Site.Asked.Contains(UpdateChecker.LatestUri.ToString());

        public void Dispose() { _session.Dispose(); _sp.Dispose(); }
    }

    private static async Task RunBriefly(UpdateBackgroundService service, Func<bool> until)
    {
        await service.StartAsync(CancellationToken.None);
        for (int i = 0; i < 100 && !until(); i++) await Task.Delay(20);
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task The_local_terminal_checks_the_website_at_startup_with_no_browser_open()
    {
        using var rig = new Rig(_root, HostMode.Full);
        await RunBriefly(rig.Service, () => rig.AskedTheSite);
        Assert.True(rig.AskedTheSite);
    }

    [Theory]
    [InlineData(HostMode.Demo)]
    [InlineData(HostMode.Hosted)]
    public async Task The_demo_and_the_hosted_server_never_check(HostMode mode)
    {
        using var rig = new Rig(_root, mode);
        await rig.Service.StartAsync(CancellationToken.None);
        // It returns at once; one that went on to check would still be waiting an hour.
        var run = rig.Service.ExecuteTask!;
        bool returned = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(5))) == run;
        await rig.Service.StopAsync(CancellationToken.None);
        Assert.True(returned, "the checker kept running");
        Assert.Empty(rig.Site.Asked);
    }

    [Fact]
    public async Task With_automatic_checks_off_the_website_is_not_asked()
    {
        using var rig = new Rig(_root, HostMode.Full, automatic: false);
        await RunBriefly(rig.Service, () => false);
        Assert.False(rig.AskedTheSite);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Automatic_checks_are_on_unless_turned_off(bool? stored, bool expected)
    {
        using var rig = new Rig(_root, HostMode.Full, stored);
        Assert.Equal(expected, rig.Service.AutoCheck());
    }
}
