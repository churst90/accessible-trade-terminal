using System.Security.Cryptography;
using System.Text;
using AccessibleTrader.Core.Services.Updates;
using Xunit;

namespace AccessibleTrader.Tests.Updates;

public class UpdateCheckerTests
{
    private static readonly UpdatePackage Linux =
        new(UpdatePackage.KindWebHostLinux, "AccessibleTrader-WebHost-{version}-linux-x64.zip");
    private static readonly UpdateVersion Running = new(2, 19, 0);
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private sealed class Key : IDisposable
    {
        public readonly ECDsa Ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        public string Public => Convert.ToBase64String(Ecdsa.ExportSubjectPublicKeyInfo());
        public byte[] Sign(byte[] data) => Ecdsa.SignData(data, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        public void Dispose() => Ecdsa.Dispose();
    }


    private static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s);

    private static string Manifest(string version, string asset) =>
        $$"""{ "version": "{{version}}", "assets": { "{{asset}}": "{{Hash}}" } }""";

    /// <summary>The website says <paramref name="latest"/>; that tag's release holds <paramref name="manifest"/> signed by <paramref name="signer"/>.</summary>
    private static FakeUpdateFetcher Site(string latest, string manifest, Key signer, string? tag = null)
    {
        tag ??= "v" + latest;
        var f = new FakeUpdateFetcher();
        f.Files[UpdateChecker.LatestUri.ToString()] = Utf8($$"""{ "version": "{{latest}}", "tag": "{{tag}}", "notes": "https://accessibletrader.com/notes" }""");
        byte[] m = Utf8(manifest);
        f.Files[UpdateChecker.AssetUri(tag, UpdateManifest.FileName).ToString()] = m;
        f.Files[UpdateChecker.AssetUri(tag, UpdateManifest.SignatureFileName).ToString()] = signer.Sign(m);
        return f;
    }

    private static Task<UpdateCheckResult> Check(FakeUpdateFetcher f, Key trusted) =>
        new UpdateChecker(f, new[] { trusted.Public }).CheckAsync(Running, Linux, CancellationToken.None);

    [Fact]
    public async Task A_newer_signed_release_is_available()
    {
        using var key = new Key();
        var r = await Check(Site("2.20.0", Manifest("2.20.0", "AccessibleTrader-WebHost-2.20.0-linux-x64.zip"), key), key);
        Assert.Equal(UpdateCheckOutcome.Available, r.Outcome);
        Assert.Equal(new UpdateVersion(2, 20, 0), r.Available);
        Assert.Equal("Version 2.20.0 is available.", r.Message);
        Assert.Equal("https://accessibletrader.com/notes", r.Notes?.ToString());
    }

    [Theory]
    [InlineData("2.19.0")]
    [InlineData("2.18.3")]
    public async Task The_same_or_an_older_version_is_up_to_date(string latest)
    {
        using var key = new Key();
        var r = await Check(Site(latest, Manifest(latest, $"AccessibleTrader-WebHost-{latest}-linux-x64.zip"), key), key);
        Assert.Equal(UpdateCheckOutcome.UpToDate, r.Outcome);
        Assert.Equal("You are up to date. Version 2.19.0.", r.Message);
    }

    [Fact]
    public async Task A_manifest_signed_by_another_key_is_refused()
    {
        using var key = new Key();
        using var other = new Key();
        var r = await Check(Site("2.20.0", Manifest("2.20.0", "AccessibleTrader-WebHost-2.20.0-linux-x64.zip"), other), key);
        Assert.Equal(UpdateCheckOutcome.Failed, r.Outcome);
        Assert.Equal(UpdateChecker.SignatureFailure, r.Message);
        Assert.Null(r.Manifest);
    }

    [Fact]
    public async Task A_manifest_changed_after_signing_is_refused()
    {
        using var key = new Key();
        var f = Site("2.20.0", Manifest("2.20.0", "AccessibleTrader-WebHost-2.20.0-linux-x64.zip"), key);
        string url = UpdateChecker.AssetUri("v2.20.0", UpdateManifest.FileName).ToString();
        f.Files[url] = Utf8(Manifest("2.20.0", "AccessibleTrader-WebHost-2.20.0-linux-x64.zip").Replace("0123", "f123"));
        var r = await Check(f, key);
        Assert.Equal(UpdateCheckOutcome.Failed, r.Outcome);
    }

    [Fact]
    public async Task A_missing_signature_is_refused()
    {
        using var key = new Key();
        var f = Site("2.20.0", Manifest("2.20.0", "AccessibleTrader-WebHost-2.20.0-linux-x64.zip"), key);
        f.Files.Remove(UpdateChecker.AssetUri("v2.20.0", UpdateManifest.SignatureFileName).ToString());
        Assert.Equal(UpdateCheckOutcome.Failed, (await Check(f, key)).Outcome);
    }

    [Fact]
    public async Task An_older_signed_manifest_cannot_pass_as_the_newer_version()
    {
        // The website (taken over) names 2.20.0; the release behind that tag holds a genuine,
        // signed 2.18.0 manifest. Installing it would be a downgrade.
        using var key = new Key();
        var r = await Check(Site("2.20.0", Manifest("2.18.0", "AccessibleTrader-WebHost-2.18.0-linux-x64.zip"), key), key);
        Assert.Equal(UpdateCheckOutcome.Failed, r.Outcome);
        Assert.Equal(UpdateChecker.SignatureFailure, r.Message);
    }

    [Fact]
    public async Task A_signed_manifest_naming_another_version_is_refused_even_with_this_copys_file()
    {
        using var key = new Key();
        var r = await Check(Site("2.20.0", Manifest("2.18.0", "AccessibleTrader-WebHost-2.20.0-linux-x64.zip"), key), key);
        Assert.Equal(UpdateCheckOutcome.Failed, r.Outcome);
    }

    [Fact]
    public async Task A_release_without_this_copys_file_is_refused()
    {
        using var key = new Key();
        var r = await Check(Site("2.20.0", Manifest("2.20.0", "AccessibleTrader-WebHost-2.20.0-osx-arm64.zip"), key), key);
        Assert.Equal(UpdateCheckOutcome.Failed, r.Outcome);
    }

    [Theory]
    [InlineData("2.20.0-rc1", "v2.20.0-rc1")]
    [InlineData("2.20.0", "v2.19.9")]
    public async Task A_pre_release_or_a_tag_naming_another_version_is_not_offered(string latest, string tag)
    {
        using var key = new Key();
        var r = await Check(Site(latest, Manifest("2.20.0", "AccessibleTrader-WebHost-2.20.0-linux-x64.zip"), key, tag), key);
        Assert.Equal(UpdateCheckOutcome.Failed, r.Outcome);
    }

    [Fact]
    public async Task A_network_failure_says_nothing_changed()
    {
        using var key = new Key();
        var f = new FakeUpdateFetcher { Throw = new HttpRequestException("down") };
        var r = await Check(f, key);
        Assert.Equal(UpdateCheckOutcome.Failed, r.Outcome);
        Assert.Equal(UpdateChecker.NetworkFailure, r.Message);
    }

    [Fact]
    public void The_release_key_loads()
    {
        using var ecdsa = ECDsa.Create();
        ecdsa.ImportSubjectPublicKeyInfo(Convert.FromBase64String(UpdateSignature.ReleaseKey2026), out _);
        Assert.Equal(256, ecdsa.KeySize);
    }
}

public class UpdateTypesTests
{
    [Theory]
    [InlineData("2.19.0", true)]
    [InlineData("v2.19.0", true)]
    [InlineData("2.19.0+f44a59f5", true)]
    [InlineData("2.19.0-rc1", false)]
    [InlineData("2.19", false)]
    [InlineData("2.19.x", false)]
    [InlineData(" ", false)]
    public void Version_parses_release_versions_only(string text, bool ok) =>
        Assert.Equal(ok, UpdateVersion.TryParse(text, out _));

    [Fact]
    public void Versions_compare_by_number_not_text()
    {
        Assert.True(new UpdateVersion(2, 10, 0) > new UpdateVersion(2, 9, 9));
        Assert.True(new UpdateVersion(3, 0, 0) > new UpdateVersion(2, 99, 99));
        Assert.False(new UpdateVersion(2, 19, 0) > new UpdateVersion(2, 19, 0));
    }

    [Theory]
    [InlineData("""{"kind":"webhost-linux","asset":"AccessibleTrader-WebHost-{version}-linux-x64.zip"}""", true)]
    [InlineData("""{"kind":"somewhere-else","asset":"x-{version}.zip"}""", false)]
    [InlineData("""{"kind":"windows-zip","asset":"no-version.zip"}""", false)]
    [InlineData("""{"kind":"windows-zip","asset":"../x-{version}.zip"}""", false)]
    [InlineData("""not json""", false)]
    public void Package_marker_is_read_strictly(string json, bool ok) =>
        Assert.Equal(ok, UpdatePackage.Parse(json) != null);

    [Fact]
    public void Only_the_mac_app_does_not_install_itself()
    {
        Assert.False(new UpdatePackage(UpdatePackage.KindMacOsApp, "x-{version}.zip").InstallsItself);
        Assert.True(new UpdatePackage(UpdatePackage.KindWindowsSetup, "x-{version}.exe").InstallsItself);
    }

    [Fact]
    public void A_missing_marker_means_no_updater()
    {
        string dir = Path.Combine(Path.GetTempPath(), "att-upd-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try { Assert.Null(UpdatePackage.TryLoad(dir)); }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Manifest_matches_only_the_listed_hash()
    {
        byte[] content = Encoding.UTF8.GetBytes("the zip");
        string hash = Convert.ToHexStringLower(SHA256.HashData(content));
        var m = UpdateManifest.Parse(Encoding.UTF8.GetBytes($$$"""{"version":"2.20.0","assets":{"a.zip":"{{{hash}}}"}}"""))!;
        Assert.True(m.Matches("a.zip", new MemoryStream(content)));
        Assert.False(m.Matches("a.zip", new MemoryStream(Encoding.UTF8.GetBytes("the zip!"))));
        Assert.False(m.Matches("b.zip", new MemoryStream(content)));
    }
}

public class UpdateRulesTests
{
    private static readonly UpdateVersion Running = new(2, 19, 0);
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
    private static UpdateCheckResult Found(string v) =>
        new(UpdateCheckOutcome.Available, "x", new UpdateManifest(UpdateVersion.TryParse(v, out var p) ? p : default, new Dictionary<string, string>(), null));

    [Fact]
    public void A_version_is_announced_once()
    {
        var s = UpdateRules.Checked(UpdateState.Empty, Found("2.20.0"), Now);
        Assert.Equal(new UpdateVersion(2, 20, 0), UpdateRules.ToAnnounce(s, Running));
        s = UpdateRules.Announced(s, new UpdateVersion(2, 20, 0));
        s = UpdateRules.Checked(s, Found("2.20.0"), Now.AddHours(1));
        Assert.Null(UpdateRules.ToAnnounce(s, Running));
    }

    [Fact]
    public void A_newer_version_is_announced_after_an_older_one()
    {
        var s = UpdateRules.Announced(UpdateRules.Checked(UpdateState.Empty, Found("2.20.0"), Now), new UpdateVersion(2, 20, 0));
        s = UpdateRules.Checked(s, Found("2.21.0"), Now.AddHours(1));
        Assert.Equal(new UpdateVersion(2, 21, 0), UpdateRules.ToAnnounce(s, Running));
    }

    [Fact]
    public void A_skipped_version_is_not_announced_or_offered_at_startup()
    {
        var s = UpdateRules.Skipped(UpdateRules.Checked(UpdateState.Empty, Found("2.20.0"), Now), new UpdateVersion(2, 20, 0));
        Assert.Null(UpdateRules.ToAnnounce(s, Running));
        Assert.Null(UpdateRules.ToOfferAtStartup(s, Running));
        Assert.Equal(new UpdateVersion(2, 20, 0), UpdateRules.ToOfferAtStartup(UpdateRules.StopSkipping(s), Running));
    }

    [Fact]
    public void An_announced_version_is_still_offered_at_startup()
    {
        var s = UpdateRules.Announced(UpdateRules.Checked(UpdateState.Empty, Found("2.20.0"), Now), new UpdateVersion(2, 20, 0));
        Assert.Equal(new UpdateVersion(2, 20, 0), UpdateRules.ToOfferAtStartup(s, Running));
    }

    [Fact]
    public void Nothing_is_offered_once_that_version_is_running()
    {
        var s = UpdateRules.Checked(UpdateState.Empty, Found("2.20.0"), Now);
        Assert.Null(UpdateRules.ToOfferAtStartup(s, new UpdateVersion(2, 20, 0)));
        Assert.Null(UpdateRules.ToAnnounce(s, new UpdateVersion(2, 20, 0)));
    }

    [Fact]
    public void Up_to_date_clears_what_was_known_and_a_failure_keeps_it()
    {
        var s = UpdateRules.Checked(UpdateState.Empty, Found("2.20.0"), Now);
        var failed = UpdateRules.Checked(s, new UpdateCheckResult(UpdateCheckOutcome.Failed, UpdateChecker.NetworkFailure), Now.AddHours(1));
        Assert.Equal("2.20.0", failed.AvailableVersion);
        Assert.Equal(UpdateChecker.NetworkFailure, failed.LastResult);
        var upToDate = UpdateRules.Checked(s, new UpdateCheckResult(UpdateCheckOutcome.UpToDate, "up"), Now.AddHours(1));
        Assert.Null(upToDate.AvailableVersion);
    }

    [Fact]
    public void The_start_after_a_hand_over_says_whether_the_version_went_in_and_forgets_the_hand_over()
    {
        var v = new UpdateVersion(2, 20, 0);
        var handed = UpdateRules.HandingOver(UpdateState.Empty, v);
        Assert.Equal("2.20.0", handed.InstallingVersion);

        var went = UpdateRules.Started(handed, v);
        Assert.Equal("Accessible Trader 2.20.0 is installed.", went.AfterUpdateNotice);
        Assert.Null(went.InstallingVersion);

        var back = UpdateRules.Started(handed, Running);
        Assert.Equal("The update to version 2.20.0 did not finish. Version 2.19.0 is still installed. "
            + "Choose Download update to try again.", back.AfterUpdateNotice);
        Assert.Null(back.InstallingVersion);

        // Something newer was installed some other way: nothing to say about 2.20.0.
        var newer = UpdateRules.Started(handed, new UpdateVersion(2, 21, 0));
        Assert.Null(newer.AfterUpdateNotice);
        Assert.Null(newer.InstallingVersion);

        Assert.Same(UpdateState.Empty, UpdateRules.Started(UpdateState.Empty, v));
        Assert.Null(UpdateRules.HandOverFailed(handed).InstallingVersion);
    }
}
