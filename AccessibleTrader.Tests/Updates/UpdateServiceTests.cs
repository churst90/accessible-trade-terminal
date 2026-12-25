using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Updates;
using Xunit;

namespace AccessibleTrader.Tests.Updates;

/// <summary>
/// The updater while the terminal runs (docs/UPDATER_DESIGN.md sections 3 and 4): the hourly
/// check, each version announced once and recorded first, Check now, Skip and Not now, and the
/// download spoken in quarters before the hand-over.
/// </summary>
public class UpdateServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "att-updsvc-" + Guid.NewGuid().ToString("N"));
    private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private static readonly UpdateVersion Running = new(2, 18, 0);
    private static readonly UpdateVersion V2 = new(2, 19, 0);
    private static readonly UpdatePackage Server = new(UpdatePackage.KindWebHostWindows, "AccessibleTrader-WebHost-{version}-win-x64.zip");
    private const string Asset = "AccessibleTrader-WebHost-2.19.0-win-x64.zip";

    public UpdateServiceTests()
    {
        Directory.CreateDirectory(P("copy", "app"));
        File.WriteAllText(P("copy", "Accessible Trader.exe"), "launcher");
    }

    public void Dispose()
    {
        _key.Dispose();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private string P(params string[] parts) => Path.Combine(new[] { _root }.Concat(parts).ToArray());

    private sealed class Paths(string root) : IPlatformPathService
    {
        public string AppDataDirectory { get; } = root;
        public string CacheDirectory { get; } = root;
    }

    private sealed class Presenter : IUpdatePresenter
    {
        public readonly List<UpdateOffer> Announced = new();
        public readonly List<string> Said = new();
        public readonly List<UpdateRestartPlan> HandedOver = new();
        public Func<UpdateOffer, Task>? OnAnnounce;
        public TaskCompletionSource<string>? Hold;
        public readonly TaskCompletionSource Arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task AnnounceAsync(UpdateOffer offer)
        {
            if (OnAnnounce != null) await OnAnnounce(offer);
            Announced.Add(offer);
        }

        public void Speak(string sentence) => Said.Add(sentence);

        public Task<string> HandOverAsync(UpdateRestartPlan plan)
        {
            HandedOver.Add(plan);
            Arrived.TrySetResult();
            return Hold?.Task ?? Task.FromResult("The terminal could not be closed.");
        }
    }

    private static byte[] Zip()
    {
        var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text) in new[]
            {
                ("AccessibleTrader-WebHost-2.19.0/app/server.exe", "v2"),
                ("AccessibleTrader-WebHost-2.19.0/app/update-package.json",
                    """{"kind":"webhost-windows","asset":"AccessibleTrader-WebHost-{version}-win-x64.zip"}"""),
            })
            {
                using var w = new StreamWriter(z.CreateEntry(name).Open());
                w.Write(text);
            }
        return ms.ToArray();
    }

    /// <summary>The website says <paramref name="latest"/>, its release signed and holding <paramref name="zip"/>.</summary>
    private FakeUpdateFetcher Site(string latest = "2.19.0", byte[]? zip = null, byte[]? served = null)
    {
        zip ??= Zip();
        var f = new FakeUpdateFetcher();
        f.Files[UpdateChecker.LatestUri.ToString()] = Encoding.UTF8.GetBytes(
            $$"""{ "version": "{{latest}}", "tag": "v{{latest}}", "notes": "https://accessibletrader.com/notes/{{latest}}" }""");
        string asset = $"AccessibleTrader-WebHost-{latest}-win-x64.zip";
        byte[] m = Encoding.UTF8.GetBytes(
            $$"""{ "version": "{{latest}}", "assets": { "{{asset}}": "{{Convert.ToHexStringLower(SHA256.HashData(zip))}}" } }""");
        f.Files[UpdateChecker.AssetUri("v" + latest, UpdateManifest.FileName).ToString()] = m;
        f.Files[UpdateChecker.AssetUri("v" + latest, UpdateManifest.SignatureFileName).ToString()] =
            _key.SignData(m, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        f.Files[UpdateChecker.AssetUri("v" + latest, asset).ToString()] = served ?? zip;
        return f;
    }

    private UpdateStateStore Store() => new(new Paths(P("data")));

    private UpdateService Service(FakeUpdateFetcher f, Presenter p, UpdatePackage? package = null,
        Func<TimeSpan, CancellationToken, Task>? delay = null) =>
        new(package ?? Server, Running,
            new UpdateChecker(f, new[] { Convert.ToBase64String(_key.ExportSubjectPublicKeyInfo()) }),
            new UpdateInstaller(f, new Version(10, 0, 16)), Store(), p, P("copy", "app"), P("downloads"),
            () => new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc), delay);

    /// <summary>An hourly wait that ends the run after <paramref name="rounds"/> rounds, and records each wait.</summary>
    private sealed class Clock(int rounds)
    {
        public readonly List<TimeSpan> Waits = new();
        public readonly CancellationTokenSource Stop = new();
        public Task Delay(TimeSpan t, CancellationToken ct)
        {
            Waits.Add(t);
            if (Waits.Count >= rounds) Stop.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }
    }

    private async Task<UpdateService> RunFor(int rounds, FakeUpdateFetcher f, Presenter p, Func<bool>? auto = null,
        List<TimeSpan>? waits = null)
    {
        var clock = new Clock(rounds);
        var s = Service(f, p, delay: clock.Delay);
        await s.RunAsync(auto ?? (() => true), clock.Stop.Token);
        waits?.AddRange(clock.Waits);
        return s;
    }

    // ── Checking and announcing ──────────────────────────────────────────────

    [Fact]
    public async Task It_checks_at_once_then_every_hour_and_announces_a_version_once()
    {
        var f = Site();
        var p = new Presenter();
        var waits = new List<TimeSpan>();

        await RunFor(3, f, p, waits: waits);

        Assert.Equal(new[] { TimeSpan.FromHours(1), TimeSpan.FromHours(1), TimeSpan.FromHours(1) }, waits);
        Assert.Equal(3, f.Asked.Count(u => u == UpdateChecker.LatestUri.ToString()));
        var offer = Assert.Single(p.Announced);
        Assert.Equal(new UpdateOffer(V2, Running, new Uri("https://accessibletrader.com/notes/2.19.0"), true), offer);
        Assert.Empty(p.Said);
    }

    [Fact]
    public async Task A_restart_does_not_announce_the_same_version_again_and_a_newer_one_is()
    {
        await RunFor(1, Site(), new Presenter());

        var again = new Presenter();
        await RunFor(1, Site(), again);
        Assert.Empty(again.Announced);

        var newer = new Presenter();
        await RunFor(1, Site("2.20.0"), newer);
        Assert.Equal(new UpdateVersion(2, 20, 0), Assert.Single(newer.Announced).Version);
    }

    [Fact]
    public async Task The_version_is_recorded_before_it_is_announced()
    {
        var p = new Presenter();
        string? seen = null;
        p.OnAnnounce = async _ => seen = (await Store().ReadAsync()).AnnouncedVersion;
        await RunFor(1, Site(), p);
        Assert.Equal("2.19.0", seen);
    }

    [Fact]
    public async Task With_automatic_checks_off_nothing_is_fetched_but_the_hour_still_passes()
    {
        var f = Site();
        var waits = new List<TimeSpan>();
        await RunFor(2, f, new Presenter(), auto: () => false, waits: waits);
        Assert.Empty(f.Asked);
        Assert.Equal(2, waits.Count);
    }

    [Fact]
    public async Task A_copy_without_a_marker_never_checks()
    {
        var f = Site();
        var s = new UpdateService(null, Running, new UpdateChecker(f), new UpdateInstaller(f), Store(), new Presenter(),
            P("copy", "app"), P("downloads"));
        // Returns at once: no hourly loop is left running for a copy that cannot update.
        Assert.True(s.RunAsync(() => true, CancellationToken.None).IsCompleted);
        Assert.Empty(f.Asked);
        Assert.Null(await s.CheckNowAsync(CancellationToken.None));
        Assert.False(s.Enabled);
    }

    [Fact]
    public async Task A_copy_without_a_marker_offers_nothing_at_startup_even_with_a_version_on_record()
    {
        await Service(Site(), new Presenter()).CheckNowAsync(CancellationToken.None);
        var f = Site();
        var s = new UpdateService(null, Running, new UpdateChecker(f), new UpdateInstaller(f), Store(), new Presenter(),
            P("copy", "app"), P("downloads"));
        await s.LoadAsync();
        Assert.Equal("2.19.0", s.Status.State.AvailableVersion);
        Assert.Null(s.OfferAtStartup());
    }

    [Fact]
    public async Task A_failed_check_is_recorded_and_says_nothing()
    {
        var f = new FakeUpdateFetcher { Throw = new HttpRequestException("down") };
        var p = new Presenter();
        var s = await RunFor(1, f, p);
        Assert.Empty(p.Announced);
        Assert.Empty(p.Said);
        Assert.Equal(UpdateChecker.NetworkFailure, s.Status.State.LastResult);
        Assert.Equal(new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc), s.Status.State.LastCheckUtc);
    }

    [Fact]
    public async Task Check_now_shows_the_result_in_the_tab_without_the_chime_or_window()
    {
        var p = new Presenter();
        var s = Service(Site(), p);
        var r = await s.CheckNowAsync(CancellationToken.None);
        Assert.Equal(UpdateCheckOutcome.Available, r!.Outcome);
        Assert.Equal(V2, s.Status.Available(Running));
        Assert.Empty(p.Announced);

        // And the hourly check after it does not announce it either.
        await RunFor(1, Site(), p);
        Assert.Empty(p.Announced);
    }

    [Fact]
    public async Task Up_to_date_clears_a_version_known_before()
    {
        var s = Service(Site(), new Presenter());
        await s.CheckNowAsync(CancellationToken.None);
        var later = Service(Site("2.18.0"), new Presenter());
        await later.CheckNowAsync(CancellationToken.None);
        Assert.Null(later.Status.Available(Running));
        Assert.Equal("You are up to date. Version 2.18.0.", later.Status.State.LastResult);
    }

    // ── At startup, Skip and Not now ─────────────────────────────────────────

    [Fact]
    public async Task Not_now_in_one_tab_tells_the_others_so_they_drop_the_window()
    {
        await Service(Site(), new Presenter()).CheckNowAsync(CancellationToken.None);
        var s = Service(new FakeUpdateFetcher(), new Presenter());
        await s.LoadAsync();
        int changed = 0;
        s.Changed += () => changed++;

        s.NotNow(V2);

        Assert.Equal(1, changed);
        Assert.Null(s.OfferAtStartup());
    }

    [Fact]
    public void This_copy_without_a_marker_in_its_folder_is_off()
    {
        using var http = new HttpClient();
        var s = UpdateService.ForThisCopy(new Paths(P("data")), new Presenter(), http, P("copy", "app"));
        Assert.False(s.Enabled);
        Assert.Null(s.Package);
    }

    [Fact]
    public async Task At_startup_a_known_version_is_offered_until_skipped_or_put_off()
    {
        await Service(Site(), new Presenter()).CheckNowAsync(CancellationToken.None);

        var s = Service(new FakeUpdateFetcher(), new Presenter());
        Assert.Null(s.OfferAtStartup());          // not read yet
        await s.LoadAsync();
        Assert.Equal(V2, s.OfferAtStartup()!.Version);

        s.NotNow(V2);
        Assert.Null(s.OfferAtStartup());
        var nextRun = Service(new FakeUpdateFetcher(), new Presenter());
        await nextRun.LoadAsync();
        Assert.Equal(V2, nextRun.OfferAtStartup()!.Version);

        await nextRun.SkipAsync(V2);
        Assert.Null(nextRun.OfferAtStartup());
        Assert.Equal("2.19.0", (await Store().ReadAsync()).SkippedVersion);

        await nextRun.StopSkippingAsync();
        Assert.Equal(V2, nextRun.OfferAtStartup()!.Version);
    }

    [Fact]
    public async Task A_skipped_version_is_not_announced_but_the_next_one_is()
    {
        var s = Service(Site(), new Presenter());
        await s.SkipAsync(V2);
        var p = new Presenter();
        await RunFor(1, Site(), p);
        Assert.Empty(p.Announced);
        await RunFor(1, Site("2.20.0"), p);
        Assert.Single(p.Announced);
    }

    [Fact]
    public async Task The_mac_app_is_offered_the_download_page_and_installs_nothing()
    {
        var mac = UpdatePackage.MacOsApp;
        var p = new Presenter();
        var f = MacSite();
        var s = Service(f, p, mac);
        await s.CheckNowAsync(CancellationToken.None);
        await s.LoadAsync();
        Assert.False(s.OfferAtStartup()!.InstallsItself);
        Assert.False(await s.InstallAsync(CancellationToken.None));
        Assert.Empty(p.HandedOver);
        Assert.Empty(p.Said);   // the button is not there; nothing starts
        Assert.DoesNotContain(f.Asked, u => u.EndsWith(".zip", StringComparison.Ordinal));
    }

    private FakeUpdateFetcher MacSite()
    {
        var f = new FakeUpdateFetcher();
        f.Files[UpdateChecker.LatestUri.ToString()] = Encoding.UTF8.GetBytes("""{ "version": "2.19.0", "tag": "v2.19.0" }""");
        byte[] m = Encoding.UTF8.GetBytes(
            """{ "version": "2.19.0", "assets": { "AccessibleTrader-macOS-2.19.0-universal.zip": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef" } }""");
        f.Files[UpdateChecker.AssetUri("v2.19.0", UpdateManifest.FileName).ToString()] = m;
        f.Files[UpdateChecker.AssetUri("v2.19.0", UpdateManifest.SignatureFileName).ToString()] =
            _key.SignData(m, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        return f;
    }

    // ── Installing ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Install_speaks_the_start_each_quarter_once_and_hands_over()
    {
        var f = Site();
        f.Steps = new[] { 0.1, 0.26, 0.3, 0.55, 0.8, 0.99, 1.0 };
        var p = new Presenter();
        var s = Service(f, p);
        await s.CheckNowAsync(CancellationToken.None);

        Assert.False(await s.InstallAsync(CancellationToken.None));   // the fake hand-over returns

        Assert.Equal(new[]
        {
            "Downloading Accessible Trader 2.19.0.",
            "Downloaded 25 percent of Accessible Trader 2.19.0.",
            "Downloaded 50 percent of Accessible Trader 2.19.0.",
            "Downloaded 75 percent of Accessible Trader 2.19.0.",
            "Installing Accessible Trader 2.19.0. The terminal will close and open again.",
            "The terminal could not be closed.",
        }, p.Said);
        var plan = Assert.Single(p.HandedOver);
        Assert.Equal(P("copy", "Accessible Trader.exe"), plan.FileName);
        Assert.Equal(new[] { "--apply-update", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture), "--no-launch" },
            plan.Arguments);
        Assert.True(File.Exists(P("copy", "app.new", UpdateInstaller.CompleteMark)));
        Assert.Equal(UpdatePhase.Failed, s.Status.Phase);
        Assert.Equal("The terminal could not be closed.", s.Status.Progress);
    }

    [Fact]
    public async Task Install_after_a_check_downloads_the_file_it_found_and_asks_nothing_else()
    {
        var f = Site();
        var s = Service(f, new Presenter());
        await s.CheckNowAsync(CancellationToken.None);
        f.Asked.Clear();

        await s.InstallAsync(CancellationToken.None);

        Assert.Equal(new[] { UpdateChecker.AssetUri("v2.19.0", "AccessibleTrader-WebHost-2.19.0-win-x64.zip").ToString() }, f.Asked);
    }

    [Fact]
    public async Task Install_after_another_run_found_a_newer_version_downloads_that_one()
    {
        var f = Site();
        var s = Service(f, new Presenter());
        await s.CheckNowAsync(CancellationToken.None);   // this run knows 2.19.0's manifest
        await Service(Site("2.20.0"), new Presenter()).CheckNowAsync(CancellationToken.None);   // another run, later
        foreach (var (k, v) in Site("2.20.0").Files) f.Files[k] = v;
        await s.LoadAsync();

        await s.InstallAsync(CancellationToken.None);

        Assert.Contains(UpdateChecker.AssetUri("v2.20.0", "AccessibleTrader-WebHost-2.20.0-win-x64.zip").ToString(), f.Asked);
        Assert.DoesNotContain(UpdateChecker.AssetUri("v2.19.0", "AccessibleTrader-WebHost-2.19.0-win-x64.zip").ToString(), f.Asked);
    }

    [Fact]
    public async Task Install_when_the_website_moved_on_installs_nothing_and_records_the_newer_version()
    {
        await Service(Site(), new Presenter()).CheckNowAsync(CancellationToken.None);
        var f = Site("2.20.0");
        var p = new Presenter();
        var s = Service(f, p);
        await s.LoadAsync();

        Assert.False(await s.InstallAsync(CancellationToken.None));

        Assert.Equal(new[] { "Version 2.20.0 has replaced 2.19.0 on the website. Nothing was installed. Download again to install 2.20.0." },
            p.Said);
        Assert.DoesNotContain(f.Asked, u => u.EndsWith(".zip", StringComparison.Ordinal));
        Assert.Empty(p.HandedOver);
        Assert.Equal("2.20.0", s.Status.State.AvailableVersion);
        Assert.Empty(p.Announced);   // said here; the hourly check does not chime it again
        Assert.Equal("2.20.0", (await Store().ReadAsync()).AnnouncedVersion);

        Assert.False(await s.InstallAsync(CancellationToken.None));   // the fake hand-over returns
        Assert.Single(p.HandedOver);
    }

    [Fact]
    public async Task A_copy_whose_launcher_is_missing_says_so_and_hands_nothing_over()
    {
        var f = Site();
        var p = new Presenter();
        var s = Service(f, p);
        await s.CheckNowAsync(CancellationToken.None);
        File.Delete(P("copy", "Accessible Trader.exe"));

        Assert.False(await s.InstallAsync(CancellationToken.None));

        Assert.Equal(UpdateInstaller.LayoutFailure, p.Said[^1]);
        Assert.Empty(p.HandedOver);
        Assert.Equal(UpdatePhase.Failed, s.Status.Phase);
    }

    [Fact]
    public async Task Install_in_a_later_run_verifies_the_manifest_again_first()
    {
        await Service(Site(), new Presenter()).CheckNowAsync(CancellationToken.None);

        var f = Site();
        var p = new Presenter();
        var s = Service(f, p);
        await s.LoadAsync();
        await s.InstallAsync(CancellationToken.None);

        Assert.Contains(UpdateChecker.AssetUri("v2.19.0", UpdateManifest.SignatureFileName).ToString(), f.Asked);
        Assert.Single(p.HandedOver);
    }

    [Fact]
    public async Task Install_of_a_version_no_longer_offered_says_so_and_downloads_nothing()
    {
        await Service(Site(), new Presenter()).CheckNowAsync(CancellationToken.None);
        var f = Site("2.18.0");
        var p = new Presenter();
        var s = Service(f, p);
        await s.LoadAsync();

        Assert.False(await s.InstallAsync(CancellationToken.None));
        Assert.Equal(new[] { "Version 2.19.0 is no longer offered. You are up to date." }, p.Said);
        Assert.DoesNotContain(f.Asked, u => u.EndsWith(".zip", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_damaged_download_is_spoken_and_nothing_is_handed_over()
    {
        var f = Site(served: new byte[] { 1, 2, 3 });
        var p = new Presenter();
        var s = Service(f, p);
        await s.CheckNowAsync(CancellationToken.None);

        Assert.False(await s.InstallAsync(CancellationToken.None));
        Assert.Equal(UpdateInstaller.DamagedFailure, p.Said[^1]);
        Assert.Empty(p.HandedOver);
        Assert.Equal(UpdatePhase.Failed, s.Status.Phase);
    }

    [Fact]
    public async Task A_hand_over_is_recorded_before_it_starts_and_kept_while_the_launcher_waits()
    {
        var f = Site();
        var p = new Presenter { Hold = new TaskCompletionSource<string>() };
        var s = Service(f, p);
        await s.CheckNowAsync(CancellationToken.None);

        var install = s.InstallAsync(CancellationToken.None);
        await p.Arrived.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal("2.19.0", (await Store().ReadAsync()).InstallingVersion);

        p.Hold.SetResult(UpdateHandOver.DidNotClose);
        Assert.False(await install);
        Assert.Equal("2.19.0", (await Store().ReadAsync()).InstallingVersion);
    }

    [Fact]
    public async Task A_hand_over_that_started_nothing_is_forgotten()
    {
        var f = Site();
        var p = new Presenter();   // "The terminal could not be closed.": nothing was started
        var s = Service(f, p);
        await s.CheckNowAsync(CancellationToken.None);

        Assert.False(await s.InstallAsync(CancellationToken.None));
        Assert.Null((await Store().ReadAsync()).InstallingVersion);
        Assert.Null(s.Status.State.InstallingVersion);
    }

    [Fact]
    public async Task After_the_update_the_next_start_says_it_is_installed_once()
    {
        await Store().MutateAsync(st => UpdateRules.HandingOver(st, Running));
        var s = Service(Site(), new Presenter());
        await s.LoadAsync();

        Assert.Null((await Store().ReadAsync()).InstallingVersion);
        Assert.Equal("Accessible Trader 2.18.0 is installed.", await s.TakeAfterUpdateNoticeAsync());
        Assert.Null(await s.TakeAfterUpdateNoticeAsync());
        Assert.Null((await Store().ReadAsync()).AfterUpdateNotice);

        // A restart after that says nothing.
        var again = Service(Site(), new Presenter());
        await again.LoadAsync();
        Assert.Null(await again.TakeAfterUpdateNoticeAsync());
    }

    [Fact]
    public async Task When_the_old_version_was_put_back_the_next_start_says_so()
    {
        await Store().MutateAsync(st => UpdateRules.HandingOver(st, V2));
        var s = Service(Site(), new Presenter());
        await s.LoadAsync();

        Assert.Equal("The update to version 2.19.0 did not finish. Version 2.18.0 is still installed. "
            + "Choose Download update to try again.", await s.TakeAfterUpdateNoticeAsync());
    }

    [Fact]
    public async Task Install_with_nothing_known_says_to_check()
    {
        var p = new Presenter();
        Assert.False(await Service(Site(), p).InstallAsync(CancellationToken.None));
        Assert.Equal(new[] { "No newer version is known. Choose Check now." }, p.Said);
    }

    [Fact]
    public async Task One_job_at_a_time_a_check_during_an_install_does_nothing()
    {
        var f = Site();
        var p = new Presenter { Hold = new TaskCompletionSource<string>() };
        var s = Service(f, p);
        await s.CheckNowAsync(CancellationToken.None);

        var install = s.InstallAsync(CancellationToken.None);
        await p.Arrived.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(UpdatePhase.Installing, s.Status.Phase);
        int asked = f.Asked.Count;
        // Bounded: a second job that waits its turn instead of giving up would hang here.
        Assert.Null(await s.CheckNowAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.False(await s.InstallAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Equal(asked, f.Asked.Count);

        p.Hold.SetResult("stopped");
        Assert.False(await install);
        Assert.NotNull(await s.CheckNowAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Each_change_of_state_is_told_to_the_window_and_the_tab()
    {
        var s = Service(Site(), new Presenter());
        var phases = new List<UpdatePhase>();
        s.Changed += () => phases.Add(s.Status.Phase);
        await s.CheckNowAsync(CancellationToken.None);
        Assert.Equal(new[] { UpdatePhase.Checking, UpdatePhase.Idle }, phases);
    }
}
