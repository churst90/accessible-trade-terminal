using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using AccessibleTrader.Core.Services.Updates;
using Xunit;

namespace AccessibleTrader.Tests.Updates;

/// <summary>
/// Downloading, checking and staging an update (docs/UPDATER_DESIGN.md section 5), and the
/// hand-over each kind makes when the app exits.
/// </summary>
public class UpdateInstallerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "att-install-" + Guid.NewGuid().ToString("N"));
    private static UpdateVersion V(string s) => UpdateVersion.TryParse(s, out var v) ? v : throw new ArgumentException(s);
    private static readonly UpdateVersion V2 = V("2.19.0");
    private static readonly UpdatePackage Linux = new(UpdatePackage.KindWebHostLinux, "AccessibleTrader-WebHost-{version}-linux-x64.zip");
    private const string LinuxZip = "AccessibleTrader-WebHost-2.19.0-linux-x64.zip";

    public UpdateInstallerTests()
    {
        Directory.CreateDirectory(P("copy", "app"));
        File.WriteAllText(P("copy", "app", "server"), "v1");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private string P(params string[] parts) => Path.Combine(new[] { _root }.Concat(parts).ToArray());
    private string AppDir => P("copy", "app");
    private string Downloads => P("downloads");

    /// <summary>A zip laid out as the packaging makes it: one top folder holding app/.</summary>
    private static byte[] Zip(params (string Name, string Text)[] entries)
    {
        var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, text) in entries)
            {
                var e = z.CreateEntry(name);
                if (name.EndsWith("/server", StringComparison.Ordinal)) e.ExternalAttributes = Convert.ToInt32("100755", 8) << 16;
                using var w = new StreamWriter(e.Open());
                w.Write(text);
            }
        return ms.ToArray();
    }

    private static byte[] GoodLinuxZip() => Zip(
        ("AccessibleTrader-WebHost-2.19.0/README.txt", "readme"),
        ("AccessibleTrader-WebHost-2.19.0/accessible-trader", "starter"),
        ("AccessibleTrader-WebHost-2.19.0/app/server", "v2"),
        ("AccessibleTrader-WebHost-2.19.0/app/wwwroot/index.html", "page"),
        ("AccessibleTrader-WebHost-2.19.0/app/update-package.json",
            """{"kind":"webhost-linux","asset":"AccessibleTrader-WebHost-{version}-linux-x64.zip"}"""));

    private static UpdateManifest Manifest(string asset, byte[] bytes, string? runtime = null) =>
        new(V2, new Dictionary<string, string> { [asset] = Convert.ToHexStringLower(SHA256.HashData(bytes)) }, runtime);

    private static FakeUpdateFetcher Serving(string asset, byte[] bytes)
    {
        var f = new FakeUpdateFetcher();
        f.Files[UpdateChecker.AssetUri("v2.19.0", asset).ToString()] = bytes;
        return f;
    }

    private sealed class Progress : IProgress<double>
    {
        public readonly List<double> Seen = new();
        public void Report(double value) => Seen.Add(value);
    }

    private Task<UpdateStageResult> Stage(IUpdateFetcher f, UpdateManifest m, UpdatePackage pkg, IProgress<double>? progress = null,
        Version? runtime = null, string? appDir = null) =>
        new UpdateInstaller(f, runtime ?? new Version(10, 0, 16)).StageAsync(m, pkg, appDir ?? AppDir, Downloads, progress, CancellationToken.None);

    [Fact]
    public async Task A_good_zip_is_unpacked_into_app_new_and_marked_complete_without_touching_app()
    {
        byte[] zip = GoodLinuxZip();
        var progress = new Progress();

        var r = await Stage(Serving(LinuxZip, zip), Manifest(LinuxZip, zip), Linux, progress);

        Assert.True(r.Ok, r.Message);
        Assert.Equal("v2", File.ReadAllText(P("copy", "app.new", "server")));
        Assert.Equal("page", File.ReadAllText(P("copy", "app.new", "wwwroot", "index.html")));
        Assert.True(File.Exists(P("copy", "app.new", UpdateInstaller.CompleteMark)));
        Assert.Equal(new[] { ".complete", "server", "update-package.json", Path.Combine("wwwroot", "index.html") },
            Directory.GetFiles(P("copy", "app.new"), "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(P("copy", "app.new"), f)).Order(StringComparer.Ordinal));
        Assert.Equal("v1", File.ReadAllText(P("copy", "app", "server")));
        Assert.Empty(Directory.GetFiles(Downloads));
        Assert.Equal(new[] { 0.5, 1.0 }, progress.Seen);
        Assert.Equal(new UpdateStaged(V2, UpdatePackage.KindWebHostLinux, null), r.Staged);
        if (!OperatingSystem.IsWindows())
            Assert.True(File.GetUnixFileMode(P("copy", "app.new", "server")).HasFlag(UnixFileMode.UserExecute));
    }

    [Fact]
    public async Task An_old_app_new_is_replaced()
    {
        Directory.CreateDirectory(P("copy", "app.new"));
        File.WriteAllText(P("copy", "app.new", "stale"), "x");
        byte[] zip = GoodLinuxZip();
        Assert.True((await Stage(Serving(LinuxZip, zip), Manifest(LinuxZip, zip), Linux)).Ok);
        Assert.False(File.Exists(P("copy", "app.new", "stale")));
    }

    [Fact]
    public async Task A_file_that_does_not_match_the_manifest_is_discarded()
    {
        byte[] zip = GoodLinuxZip();
        // Laid out right, marker and all: only the hash can tell.
        byte[] other = Zip(("AccessibleTrader-WebHost-2.19.0/app/server", "tampered"),
            ("AccessibleTrader-WebHost-2.19.0/app/update-package.json",
                """{"kind":"webhost-linux","asset":"AccessibleTrader-WebHost-{version}-linux-x64.zip"}"""));

        var r = await Stage(Serving(LinuxZip, other), Manifest(LinuxZip, zip), Linux);

        Assert.Equal(UpdateInstaller.DamagedFailure, r.Message);
        Assert.False(Directory.Exists(P("copy", "app.new")));
        Assert.Empty(Directory.GetFiles(Downloads));
    }

    [Fact]
    public async Task A_missing_file_or_a_network_failure_says_so_and_leaves_nothing()
    {
        byte[] zip = GoodLinuxZip();
        var r = await Stage(new FakeUpdateFetcher(), Manifest(LinuxZip, zip), Linux);
        Assert.Equal(UpdateChecker.NetworkFailure, r.Message);

        var down = new FakeUpdateFetcher { Throw = new HttpRequestException("down") };
        r = await Stage(down, Manifest(LinuxZip, zip), Linux);
        Assert.Equal(UpdateChecker.NetworkFailure, r.Message);
        Assert.Empty(Directory.GetFiles(Downloads));
        Assert.False(Directory.Exists(P("copy", "app.new")));
    }

    [Fact]
    public async Task A_full_disk_says_so_not_that_the_network_failed()
    {
        byte[] zip = GoodLinuxZip();
        var full = new FakeUpdateFetcher { Throw = new IOException("No space left on device", 28) };
        var r = await Stage(full, Manifest(LinuxZip, zip), Linux);
        Assert.Equal(UpdateInstaller.DiskFullFailure, r.Message);
        Assert.Empty(Directory.GetFiles(Downloads));

        foreach (uint windows in new[] { 0x80070070u, 0x80070027u })
            Assert.True(UpdateInstaller.IsDiskFull(new IOException("full", unchecked((int)windows))));
        Assert.False(UpdateInstaller.IsDiskFull(new IOException("reset by peer")));
        Assert.False(UpdateInstaller.IsDiskFull(new HttpRequestException("down")));
    }

    [Fact]
    public async Task A_disk_that_fills_while_unpacking_says_so_and_leaves_nothing_half_unpacked()
    {
        byte[] zip = GoodLinuxZip();
        var installer = new UpdateInstaller(Serving(LinuxZip, zip), new Version(10, 0, 16))
        {
            UnpackFiles = (file, staged, kind) =>
            {
                Directory.CreateDirectory(staged);
                File.WriteAllText(Path.Combine(staged, "half"), "x");
                throw new IOException("No space left on device", 28);
            },
        };
        var r = await installer.StageAsync(Manifest(LinuxZip, zip), Linux, AppDir, Downloads, null, CancellationToken.None);
        Assert.False(r.Ok);
        Assert.Equal(UpdateInstaller.DiskFullFailure, r.Message);
        Assert.False(Directory.Exists(Path.Combine(Path.GetDirectoryName(AppDir)!, UpdateInstaller.NewFolder)));
        Assert.Empty(Directory.GetFiles(Downloads));
    }

    [Fact]
    public void A_real_full_disk_on_Linux_is_recognised()
    {
        // /dev/full fails every write with ENOSPC: the exception .NET really throws on a full disk.
        if (!OperatingSystem.IsLinux() || !File.Exists("/dev/full")) return;
        var ex = Assert.ThrowsAny<IOException>(() =>
        {
            using var s = new FileStream("/dev/full", FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 1);
            s.Write(new byte[4096]);
            s.Flush();
        });
        Assert.True(UpdateInstaller.IsDiskFull(ex), $"HResult {ex.HResult}: {ex.Message}");
    }

    public static TheoryData<string, string[]> BadZips() => new()
    {
        { "escapes the folder", new[] { "T/app/server", "T/app/../../../evil" } },
        { "two top folders", new[] { "T/app/server", "U/app/other" } },
        { "a file at the top", new[] { "loose.txt", "T/app/server" } },
        { "no app folder", new[] { "T/README.txt" } },
    };

    [Theory]
    [MemberData(nameof(BadZips))]
    public async Task A_zip_not_laid_out_as_the_packaging_makes_it_is_refused(string why, string[] names)
    {
        var entries = names.Select(n => (n, "x")).Append(("T/app/update-package.json",
            """{"kind":"webhost-linux","asset":"AccessibleTrader-WebHost-{version}-linux-x64.zip"}""")).ToArray();
        if (why == "no app folder") entries = entries.Take(1).ToArray();
        byte[] zip = Zip(entries);

        var r = await Stage(Serving(LinuxZip, zip), Manifest(LinuxZip, zip), Linux);

        Assert.False(r.Ok, why);
        Assert.Equal(UpdateInstaller.DamagedFailure, r.Message);
        Assert.False(Directory.Exists(P("copy", "app.new")), why);
        Assert.False(File.Exists(P("evil")), why);
    }

    [Fact]
    public async Task A_zip_of_rooted_names_is_refused()
    {
        byte[] zip = Zip(("/app/server", "v2"),
            ("/app/update-package.json", """{"kind":"webhost-linux","asset":"AccessibleTrader-WebHost-{version}-linux-x64.zip"}"""));
        var r = await Stage(Serving(LinuxZip, zip), Manifest(LinuxZip, zip), Linux);
        Assert.Equal(UpdateInstaller.DamagedFailure, r.Message);
        Assert.False(Directory.Exists(P("copy", "app.new")));
    }

    [Fact]
    public async Task A_zip_whose_marker_is_of_another_kind_is_refused()
    {
        byte[] zip = Zip(("T/app/server", "v2"),
            ("T/app/update-package.json", """{"kind":"webhost-macos","asset":"AccessibleTrader-WebHost-{version}-osx-arm64.zip"}"""));
        var r = await Stage(Serving(LinuxZip, zip), Manifest(LinuxZip, zip), Linux);
        Assert.Equal(UpdateInstaller.DamagedFailure, r.Message);
        Assert.False(Directory.Exists(P("copy", "app.new")));
    }

    [Theory]
    [InlineData(UpdatePackage.KindWindowsZip, "AccessibleTrader-Windows-{version}-win-x64.zip", false)]
    [InlineData(UpdatePackage.KindWindowsSetup, "AccessibleTrader-{version}-Windows-Setup.exe", false)]
    [InlineData(UpdatePackage.KindWebHostWindows, "AccessibleTrader-WebHost-{version}-win-x64.zip", true)]
    public async Task The_desktop_app_needs_the_runtime_the_release_asks_for_before_anything_is_downloaded(
        string kind, string assetTemplate, bool carriesItsOwn)
    {
        var pkg = new UpdatePackage(kind, assetTemplate);
        string asset = pkg.AssetFor(V2);
        var f = new FakeUpdateFetcher();

        var r = await Stage(f, Manifest(asset, new byte[] { 1 }, runtime: "10.0.17"), pkg, runtime: new Version(10, 0, 16));

        if (carriesItsOwn)
        {
            Assert.NotEqual(UpdateInstaller.RuntimeMissing(V2, "10.0.17"), r.Message);
            Assert.NotEmpty(f.Asked);
        }
        else
        {
            Assert.Equal("Version 2.19.0 needs the .NET 10.0.17 Desktop Runtime, which is not installed. Install it from dot.net, then try again.", r.Message);
            Assert.Empty(f.Asked);
        }
    }

    [Fact]
    public async Task The_runtime_the_app_runs_on_is_enough_when_it_is_that_version_or_newer()
    {
        var pkg = new UpdatePackage(UpdatePackage.KindWindowsSetup, "AccessibleTrader-{version}-Windows-Setup.exe");
        byte[] exe = { 1, 2, 3 };
        string asset = pkg.AssetFor(V2);
        var r = await Stage(Serving(asset, exe), Manifest(asset, exe, runtime: "10.0.16"), pkg, runtime: new Version(10, 0, 16));
        Assert.True(r.Ok, r.Message);
    }

    [Fact]
    public async Task Setup_is_kept_in_the_download_folder_and_no_app_new_is_made()
    {
        var pkg = new UpdatePackage(UpdatePackage.KindWindowsSetup, "AccessibleTrader-{version}-Windows-Setup.exe");
        byte[] exe = { 1, 2, 3 };
        string asset = pkg.AssetFor(V2);

        var r = await Stage(Serving(asset, exe), Manifest(asset, exe), pkg, appDir: P("Program Files", "Accessible Trader", "app"));

        Assert.True(r.Ok, r.Message);
        Assert.Equal(Path.Combine(Downloads, asset), r.Staged!.SetupPath);
        Assert.Equal(exe, File.ReadAllBytes(r.Staged.SetupPath!));
        Assert.False(File.Exists(r.Staged.SetupPath + ".part"));
    }

    [Fact]
    public async Task A_copy_not_in_an_app_folder_cannot_update_itself()
    {
        byte[] zip = GoodLinuxZip();
        Directory.CreateDirectory(P("source", "bin"));
        var f = Serving(LinuxZip, zip);
        var r = await Stage(f, Manifest(LinuxZip, zip), Linux, appDir: P("source", "bin"));
        Assert.Equal(UpdateInstaller.LayoutFailure, r.Message);
        Assert.Empty(f.Asked);
    }

    [Fact]
    public async Task A_manifest_without_this_copys_file_installs_nothing()
    {
        byte[] zip = GoodLinuxZip();
        var f = Serving(LinuxZip, zip);
        var r = await Stage(f, Manifest("AccessibleTrader-WebHost-2.19.0-osx-arm64.zip", zip), Linux);
        Assert.Equal(UpdateChecker.SignatureFailure, r.Message);
        Assert.Empty(f.Asked);
    }

    // ── The hand-over ────────────────────────────────────────────────────────

    [Fact]
    public void Each_kind_hands_over_to_the_program_that_finishes_it()
    {
        File.WriteAllText(P("copy", "Accessible Trader.exe"), "");
        string launcher = P("copy", "Accessible Trader.exe");

        var setup = UpdateInstaller.PlanRestart(new(V2, UpdatePackage.KindWindowsSetup, @"C:\t\Setup.exe"), AppDir, 42, null);
        Assert.Equal(new UpdateRestartPlan(@"C:\t\Setup.exe", setup.Arguments, 0), setup);
        Assert.Equal(new[] { "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/RELAUNCH" }, setup.Arguments);

        var zip = UpdateInstaller.PlanRestart(new(V2, UpdatePackage.KindWindowsZip, null), AppDir, 42, null);
        Assert.Equal(launcher, zip.FileName);
        Assert.Equal(new[] { "--apply-update", "42" }, zip.Arguments);

        var server = UpdateInstaller.PlanRestart(new(V2, UpdatePackage.KindWebHostWindows, null), AppDir + Path.DirectorySeparatorChar, 42, null);
        Assert.Equal(launcher, server.FileName);
        Assert.Equal(new[] { "--apply-update", "42", "--no-launch" }, server.Arguments);

        var unix = UpdateInstaller.PlanRestart(new(V2, UpdatePackage.KindWebHostMacOs, null), AppDir, 42, "restart-on-75");
        Assert.Equal(new UpdateRestartPlan(null, unix.Arguments, 75), unix);
        Assert.Empty(unix.Arguments);
    }

    [Fact]
    public void A_server_not_started_by_its_starter_says_how_to_finish()
    {
        var p = UpdateInstaller.PlanRestart(new(V2, UpdatePackage.KindWebHostLinux, null), AppDir, 42, null);
        Assert.Null(p.FileName);
        Assert.Equal(0, p.ExitCode);
        Assert.Equal("Version 2.19.0 is ready. It goes in the next time Accessible Trader is started with accessible-trader, the starter in its folder.", p.Problem);
        // Only the value the starters set; a future or foreign one is not taken on trust.
        Assert.NotNull(UpdateInstaller.PlanRestart(new(V2, UpdatePackage.KindWebHostLinux, null), AppDir, 42, "restart").Problem);
    }

    [Fact]
    public void A_windows_zip_without_its_launcher_cannot_hand_over()
    {
        var p = UpdateInstaller.PlanRestart(new(V2, UpdatePackage.KindWindowsZip, null), AppDir, 42, null);
        Assert.Equal(UpdateInstaller.LayoutFailure, p.Problem);
        Assert.Null(p.FileName);
    }

    // ── The real fetcher ─────────────────────────────────────────────────────

    private sealed class Handler(HttpStatusCode code, byte[] body, long? claimedLength = null) : HttpMessageHandler
    {
        public readonly List<HttpRequestMessage> Seen = new();
        public bool BodyRead;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Seen.Add(request);
            var content = new StreamContent(new Watched(body, () => BodyRead = true));
            content.Headers.ContentLength = claimedLength ?? body.Length;
            return Task.FromResult(new HttpResponseMessage(code) { Content = content });
        }
    }

    private sealed class Watched(byte[] body, Action onRead) : MemoryStream(body)
    {
        public override int Read(byte[] buffer, int offset, int count) { onRead(); return base.Read(buffer, offset, count); }
        public override int Read(Span<byte> buffer) { onRead(); return base.Read(buffer); }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) { onRead(); return base.ReadAsync(buffer, ct); }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) { onRead(); return base.ReadAsync(buffer, offset, count, ct); }
    }

    [Fact]
    public async Task The_fetcher_sends_only_its_version_and_kind_and_only_over_https()
    {
        var h = new Handler(HttpStatusCode.OK, new byte[] { 7, 8, 9 });
        var f = new HttpUpdateFetcher(new HttpClient(h), V("2.18.0"), "webhost-linux");

        Assert.Equal(new byte[] { 7, 8, 9 }, await f.GetAsync(new Uri("https://example.test/latest.json"), CancellationToken.None));
        Assert.Equal("AccessibleTrader/2.18.0 (webhost-linux)", h.Seen[0].Headers.UserAgent.ToString());
        Assert.Equal(new[] { "User-Agent" }, h.Seen[0].Headers.Select(x => x.Key));

        await Assert.ThrowsAsync<HttpRequestException>(() => f.GetAsync(new Uri("http://example.test/latest.json"), CancellationToken.None));
        Assert.Single(h.Seen);
    }

    [Fact]
    public async Task The_fetcher_reports_progress_and_reads_404_as_not_there()
    {
        var body = new byte[200_000];
        var h = new Handler(HttpStatusCode.OK, body);
        var f = new HttpUpdateFetcher(new HttpClient(h), V("2.18.0"), "windows-zip");
        var to = new MemoryStream();
        var progress = new Progress();

        Assert.True(await f.DownloadAsync(new Uri("https://example.test/a.zip"), to, progress, CancellationToken.None));
        Assert.Equal(body.Length, to.Length);
        Assert.Equal(1.0, progress.Seen[^1]);

        var missing = new HttpUpdateFetcher(new HttpClient(new Handler(HttpStatusCode.NotFound, Array.Empty<byte>())),
            V("2.18.0"), "windows-zip");
        Assert.False(await missing.DownloadAsync(new Uri("https://example.test/a.zip"), new MemoryStream(), null, CancellationToken.None));
        Assert.Null(await missing.GetAsync(new Uri("https://example.test/latest.json"), CancellationToken.None));
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            new HttpUpdateFetcher(new HttpClient(new Handler(HttpStatusCode.InternalServerError, Array.Empty<byte>())),
                V("2.18.0"), "windows-zip").GetAsync(new Uri("https://example.test/x"), CancellationToken.None));
    }

    [Fact]
    public async Task The_fetcher_refuses_a_large_answer_where_a_small_file_is_expected()
    {
        var h = new Handler(HttpStatusCode.OK, new byte[(1 << 20) + 1]);
        var f = new HttpUpdateFetcher(new HttpClient(h), V("2.18.0"), "windows-zip");
        await Assert.ThrowsAsync<HttpRequestException>(() => f.GetAsync(new Uri("https://example.test/latest.json"), CancellationToken.None));

        // Said to be large: refused before the body is read.
        var said = new Handler(HttpStatusCode.OK, new byte[10], claimedLength: 50L << 20);
        await Assert.ThrowsAsync<HttpRequestException>(() => new HttpUpdateFetcher(new HttpClient(said), V("2.18.0"), "windows-zip")
            .GetAsync(new Uri("https://example.test/latest.json"), CancellationToken.None));
        Assert.False(said.BodyRead);

        // Said to be small (or not said at all) but large: refused once read.
        var lies = new Handler(HttpStatusCode.OK, new byte[(1 << 20) + 1], claimedLength: 10);
        await Assert.ThrowsAsync<HttpRequestException>(() => new HttpUpdateFetcher(new HttpClient(lies), V("2.18.0"), "windows-zip")
            .GetAsync(new Uri("https://example.test/latest.json"), CancellationToken.None));
    }
}
