using System.Diagnostics;
using System.Text.Json;
using AccessibleTrader.Core.Services.Updates;
using Xunit;

namespace AccessibleTrader.Tests.Updates;

/// <summary>
/// Every download but the Mac app carries update-package.json, and the release job's payload
/// check (scripts/verify_release_payloads.py) opens each zip and refuses one whose marker names
/// another kind or another file.
/// </summary>
public class UpdateMarkerReleaseCheckTests
{
    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        return dir!.FullName;
    }

    /// <summary>Runs check_update_marker and returns its failures (empty = accepted).</summary>
    private static string Check(string marker, string kind, string assetName)
    {
        var psi = new ProcessStartInfo("python3") { RedirectStandardOutput = true, RedirectStandardError = true };
        psi.ArgumentList.Add("-I");
        psi.ArgumentList.Add("-c");
        psi.ArgumentList.Add(
            "import sys; sys.path.insert(0, sys.argv[1]); import verify_release_payloads as v; "
          + "print('|'.join(v.check_update_marker(sys.argv[2].encode(), sys.argv[3], sys.argv[4], 'm', 'why')))");
        foreach (string a in new[] { Path.Combine(RepoRoot(), "scripts"), marker, kind, assetName }) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        string output = p.StandardOutput.ReadToEnd();
        p.WaitForExit(30_000);
        Assert.True(p.ExitCode == 0, p.StandardError.ReadToEnd());
        return output.Trim();
    }

    private const string Linux = """{"kind":"webhost-linux","asset":"AccessibleTrader-WebHost-{version}-linux-x64.zip"}""";

    [Theory]
    [InlineData("AccessibleTrader-WebHost-2.19.0-linux-x64.zip")]
    [InlineData("AccessibleTrader-WebHost-2.19.0-rc1-linux-x64.zip")]
    public void A_marker_naming_this_asset_passes(string asset) =>
        Assert.Equal("", Check(Linux, "webhost-linux", asset));

    [Theory]
    [InlineData(Linux, "webhost-macos", "AccessibleTrader-WebHost-2.19.0-linux-x64.zip")]
    [InlineData(Linux, "webhost-linux", "AccessibleTrader-WebHost-2.19.0-osx-arm64.zip")]
    [InlineData("""{"kind":"webhost-linux","asset":"AccessibleTrader-WebHost-2.19.0-linux-x64.zip"}""", "webhost-linux", "AccessibleTrader-WebHost-2.19.0-linux-x64.zip")]
    [InlineData("""{"kind":"webhost-linux","asset":"x/AccessibleTrader-WebHost-{version}-linux-x64.zip"}""", "webhost-linux", "AccessibleTrader-WebHost-2.19.0-linux-x64.zip")]
    [InlineData("not json", "webhost-linux", "AccessibleTrader-WebHost-2.19.0-linux-x64.zip")]
    public void A_marker_naming_another_kind_or_file_fails_the_release(string marker, string kind, string asset) =>
        Assert.NotEqual("", Check(marker, kind, asset));

    [Theory]
    [InlineData("webhost-linux", true)]
    [InlineData("webhost-macos", false)]
    public void The_release_check_reads_the_marker_inside_the_zip(string kindInZip, bool passes)
    {
        string dir = Path.Combine(Path.GetTempPath(), "att-marker-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string zip = Path.Combine(dir, "AccessibleTrader-WebHost-2.19.0-linux-x64.zip");
            using (var z = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
            using (var w = new StreamWriter(z.CreateEntry("AccessibleTrader-WebHost-2.19.0/app/update-package.json").Open()))
                w.Write($$"""{"kind":"{{kindInZip}}","asset":"AccessibleTrader-WebHost-{version}-linux-x64.zip"}""");

            var psi = new ProcessStartInfo("python3") { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string a in new[] { "-I", "-c",
                "import sys, json; sys.path.insert(0, sys.argv[1]); import verify_release_payloads as v; "
              + "spec = next(a for a in json.load(open(sys.argv[2]))['assets'] if a['id'] == 'webhost-linux-package'); "
              + "print('|'.join(f for f in v.check_asset(v.Path(sys.argv[3]), spec)[0] if 'update-package' in f))",
                Path.Combine(RepoRoot(), "scripts"), Path.Combine(RepoRoot(), "packaging", "release-payloads.json"), zip })
                psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            string output = p.StandardOutput.ReadToEnd().Trim();
            p.WaitForExit(30_000);
            Assert.True(p.ExitCode == 0, p.StandardError.ReadToEnd());
            Assert.Equal(passes, output == "");
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Each_self_installing_download_has_a_marker_rule_and_its_script_writes_that_kind()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoRoot(), "packaging", "release-payloads.json")));
        var kinds = new Dictionary<string, string>();
        foreach (var asset in doc.RootElement.GetProperty("assets").EnumerateArray())
            foreach (var rule in asset.GetProperty("required").EnumerateArray())
                if (rule.TryGetProperty("updateKind", out var k))
                {
                    kinds[asset.GetProperty("id").GetString()!] = k.GetString()!;
                    string script = File.ReadAllText(Path.Combine(RepoRoot(), rule.GetProperty("script").GetString()!));
                    Assert.True(System.Text.RegularExpressions.Regex.IsMatch(script, @"kind\s*=\s*'" + k.GetString() + "'"),
                        $"{rule.GetProperty("script").GetString()} never writes kind {k.GetString()}");
                    Assert.NotNull(UpdatePackage.Parse($$"""{"kind":"{{k.GetString()}}","asset":"x-{version}.zip"}"""));
                }
        Assert.Equal(new Dictionary<string, string>
        {
            ["maui-windows"] = UpdatePackage.KindWindowsZip,
            ["webhost-windows-package"] = UpdatePackage.KindWebHostWindows,
            ["webhost-linux-package"] = UpdatePackage.KindWebHostLinux,
            ["webhost-macos-package"] = UpdatePackage.KindWebHostMacOs,
        }, kinds);
    }

    [Fact]
    public void The_installer_installs_its_own_marker_in_place_of_the_zips()
    {
        string iss = File.ReadAllText(Path.Combine(RepoRoot(), "packaging", "windows", "AccessibleTrader.iss"));
        Assert.Contains(@"Excludes: ""\app\update-package.json""", iss);
        Assert.Contains(@"Source: ""{#SetupMarker}""; DestDir: ""{app}\app""; DestName: ""update-package.json""", iss);
        string ps = File.ReadAllText(Path.Combine(RepoRoot(), "packaging", "windows", "package.ps1"));
        Assert.Contains("kind = 'windows-setup'; asset = 'AccessibleTrader-{version}-Windows-Setup.exe'", ps);
        Assert.Contains("\"/DSetupMarker=$setupMarker\"", ps);
    }

    [Fact]
    public void The_installer_opens_the_app_again_only_when_the_updater_asks()
    {
        string iss = File.ReadAllText(Path.Combine(RepoRoot(), "packaging", "windows", "AccessibleTrader.iss"));
        string run = iss[iss.IndexOf("[Run]", StringComparison.Ordinal)..iss.IndexOf("[UninstallDelete]", StringComparison.Ordinal)];
        Assert.Contains("Check: WizardSilent and RelaunchAsked", run);
        Assert.Contains("CompareText(ParamStr(I), '/RELAUNCH') = 0", iss);
    }
}
