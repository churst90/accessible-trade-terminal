using System.Text.Json;
using System.Text.RegularExpressions;
using AccessibleTrader.Core.Services.Updates;
using Xunit;

namespace AccessibleTrader.Tests.Updates;

/// <summary>
/// The release job signs update-manifest.json with openssl; the app checks it with .NET. The
/// fixture was written and signed the way release.yml does it (scripts/write_update_manifest.py
/// shape, openssl dgst -sha256 -sign) with a throwaway key whose public half sits beside it.
/// </summary>
public class UpdateReleaseSigningTests
{
    private static string Fixture(string name) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "UpdateManifest", name);

    private static string RepoFile(string relative)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, relative);
    }

    [Fact]
    public void An_openssl_signature_verifies_in_the_app_and_the_manifest_parses()
    {
        byte[] manifest = File.ReadAllBytes(Fixture("update-manifest.json"));
        byte[] sig = File.ReadAllBytes(Fixture("update-manifest.json.sig"));
        string key = File.ReadAllText(Fixture("test-public-key.b64")).Trim();

        Assert.True(UpdateSignature.Verify(manifest, sig, new[] { key }));
        Assert.False(UpdateSignature.Verify(manifest, sig), "the test key must not be a release key");
        var m = UpdateManifest.Parse(manifest);
        Assert.NotNull(m);
        Assert.Equal(new UpdateVersion(2, 20, 0), m!.Version);
        Assert.Equal("10.0.16", m.DotnetRuntime);
    }

    [Fact]
    public void The_release_job_signs_finished_releases_and_checks_against_the_apps_key()
    {
        string yml = File.ReadAllText(RepoFile(".github/workflows/release.yml"));
        int step = yml.IndexOf("- name: Write + sign the update manifest", StringComparison.Ordinal);
        int publish = yml.IndexOf("- name: Publish GitHub Release", StringComparison.Ordinal);
        Assert.True(step > 0 && publish > step, "the signing step must come before the release is published");
        string body = yml[step..publish];
        Assert.Contains("secrets.UPDATE_SIGNING_KEY", body);
        Assert.Contains("openssl dgst -sha256 -sign", body);
        Assert.Contains("openssl dgst -sha256 -verify", body);
        Assert.Contains("UpdateSignature.cs", body);
        Assert.Matches(new Regex(@"release/update-manifest\.json\*"), yml[publish..]);
    }

    [Fact]
    public void The_key_the_release_job_reads_is_the_one_the_app_trusts()
    {
        // The release job finds the key with this pattern; if the constant is renamed or split
        // the job fails, but that would only be seen on release day.
        string src = File.ReadAllText(RepoFile("AccessibleTrader.Core/Services/Updates/UpdateSignature.cs"));
        var m = Regex.Match(src, @"ReleaseKey2026\s*=\s*""([A-Za-z0-9+/=]+)""");
        Assert.True(m.Success);
        Assert.Equal(UpdateSignature.ReleaseKey2026, m.Groups[1].Value);
        Assert.Contains(UpdateSignature.ReleaseKey2026, UpdateSignature.ReleaseKeys);
    }

    [Fact]
    public void The_manifest_script_lists_every_shipped_file_with_its_hash()
    {
        string tmp = Path.Combine(Path.GetTempPath(), "att-manifest-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        try
        {
            File.WriteAllText(Path.Combine(tmp, "AccessibleTrader-WebHost-2.20.0-linux-x64.zip"), "z");
            File.WriteAllText(Path.Combine(tmp, "AccessibleTrader-2.20.0-Windows-Setup.exe"), "e");
            File.WriteAllText(Path.Combine(tmp, "SHA256SUMS.txt"), "not shipped by the updater");
            var psi = new System.Diagnostics.ProcessStartInfo("python3")
            {
                ArgumentList = { "-I", RepoFile("scripts/write_update_manifest.py"), tmp, "2.20.0", RepoFile("Directory.Build.props") },
                RedirectStandardOutput = true, RedirectStandardError = true,
            };
            using var p = System.Diagnostics.Process.Start(psi)!;
            p.WaitForExit(30_000);
            Assert.True(p.ExitCode == 0, p.StandardError.ReadToEnd());
            var m = UpdateManifest.Parse(File.ReadAllBytes(Path.Combine(tmp, "update-manifest.json")));
            Assert.NotNull(m);
            Assert.Equal(new UpdateVersion(2, 20, 0), m!.Version);
            Assert.Equal(2, m.Assets.Count);
            using (var z = File.OpenRead(Path.Combine(tmp, "AccessibleTrader-WebHost-2.20.0-linux-x64.zip")))
                Assert.True(m.Matches("AccessibleTrader-WebHost-2.20.0-linux-x64.zip", z));
            string props = File.ReadAllText(RepoFile("Directory.Build.props"));
            Assert.Contains($"<ShippedRuntimeVersion>{m.DotnetRuntime}</ShippedRuntimeVersion>", props);
        }
        finally { Directory.Delete(tmp, true); }
    }
}
