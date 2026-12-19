using AccessibleTrader.Core.Services;
using AccessibleTrader.Sdk.Interfaces;
using Microsoft.Extensions.Logging.Abstractions;

namespace AccessibleTrader.Tests;

/// <summary>
/// The user's own plugin trust list and what startup says about trust (2026-12-19). Until then a
/// third-party plugin could load only with ACCESSIBLETRADER_ALLOW_UNVERIFIED_PLUGINS=1, which turns
/// the check off for every file, and a refused plugin was reported only to a log the desktop app
/// does not keep. Found reviewing the AssetFeed plugin (issue #3), whose README told users to set
/// that switch.
/// </summary>
public sealed class PluginUserTrustTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "att-plugin-trust-" + Guid.NewGuid().ToString("N"));
    private string PluginDir => Path.Combine(_root, "plugins");
    private string UserDir => Path.Combine(_root, "user");
    private string BaseDir => Path.Combine(_root, "base");

    public PluginUserTrustTests()
    {
        Directory.CreateDirectory(PluginDir);
        Directory.CreateDirectory(UserDir);
        Directory.CreateDirectory(BaseDir);
    }

    public void Dispose() { try { Directory.Delete(_root, recursive: true); } catch { } }

    /// <summary>One real plugin DLL from the test output, alone in a folder of its own.</summary>
    private string OnePlugin()
    {
        var source = Directory.GetFiles(AppContext.BaseDirectory, "AccessibleTrader.Plugins.*.dll").OrderBy(f => f).First();
        var copy = Path.Combine(PluginDir, Path.GetFileName(source));
        File.Copy(source, copy);
        return copy;
    }

    private static List<IProviderPlugin> Load(PluginTrustPolicy policy, string dir)
        => new PluginLoaderService(NullLogger<PluginLoaderService>.Instance, policy).LoadPlugins<IProviderPlugin>(dir).ToList();

    [Fact]
    public void A_refused_plugin_is_recorded_with_its_name_path_and_fingerprint_once()
    {
        var dll = OnePlugin();
        var policy = PluginTrustPolicy.ForInstall(BaseDir, UserDir, unverifiedAllowed: false);

        Load(policy, PluginDir);
        Load(policy, PluginDir);   // the type cache answers the second scan; still one record
        new PluginLoaderService(NullLogger<PluginLoaderService>.Instance, policy).LoadPlugins<IProviderPlugin>(PluginDir).ToList();

        var refused = Assert.Single(policy.Refused);
        Assert.Equal(PluginTrustPolicy.DisplayNameFor(dll), refused.Name);
        Assert.DoesNotContain("AccessibleTrader.Plugins.", refused.Name);
        Assert.Equal(Path.GetFullPath(dll), refused.FilePath);
        Assert.Equal(PluginTrustPolicy.ComputeSha256(dll), refused.Sha256);
        Assert.Empty(policy.LoadedUnverified);
    }

    [Fact]
    public void Trusting_a_plugin_saves_it_in_the_user_folder_and_the_next_start_lets_it_through()
    {
        var dll = OnePlugin();
        var first = PluginTrustPolicy.ForInstall(BaseDir, UserDir, unverifiedAllowed: false);
        Load(first, PluginDir);
        var refused = Assert.Single(first.Refused);

        first.TrustByUser(refused);

        Assert.Empty(first.Refused);
        Assert.True(File.Exists(Path.Combine(UserDir, PluginTrustPolicy.UserManifestFileName)));
        Assert.False(File.Exists(Path.Combine(BaseDir, "plugins_trusted.manifest")),
            "the user's choice went next to the binary, which an installed copy cannot write");

        var next = PluginTrustPolicy.ForInstall(BaseDir, UserDir, unverifiedAllowed: false);
        Assert.Contains(PluginTrustPolicy.ComputeSha256(dll)!, next.TrustedSha256);
        var trusted = Assert.Single(next.TrustedByUser);
        Assert.Equal(refused.Name, trusted.Name);
        Load(next, PluginDir);
        Assert.Empty(next.Refused);
        Assert.True(next.RequireTrusted, "trusting one plugin must not turn the check off");
    }

    [Fact]
    public void Stop_trusting_removes_a_user_entry_but_never_a_shipped_one()
    {
        var dll = OnePlugin();
        var hash = PluginTrustPolicy.ComputeSha256(dll)!;
        File.WriteAllText(Path.Combine(BaseDir, "plugins_trusted.manifest"), hash + "  # shipped\n");
        var policy = PluginTrustPolicy.ForInstall(BaseDir, UserDir, unverifiedAllowed: false);
        policy.TrustByUser(new PluginFileRecord("Shipped too", dll, hash));
        var other = new string('A', 64);
        policy.TrustByUser(new PluginFileRecord("Other", "", other));

        Assert.True(policy.StopTrustingByUser(hash));
        Assert.True(policy.StopTrustingByUser(other));
        Assert.False(policy.StopTrustingByUser(other));

        Assert.Contains(hash, policy.TrustedSha256);
        Assert.DoesNotContain(other, policy.TrustedSha256);
        var next = PluginTrustPolicy.ForInstall(BaseDir, UserDir, unverifiedAllowed: false);
        Assert.Empty(next.TrustedByUser);
        Assert.DoesNotContain(other, next.TrustedSha256);
    }

    [Fact]
    public void The_hosted_site_has_no_user_trust_list()
    {
        var policy = PluginTrustPolicy.ForInstall(BaseDir, userDataDir: null, unverifiedAllowed: false);
        Assert.Null(policy.UserManifestPath);
        Assert.Throws<InvalidOperationException>(() =>
            policy.TrustByUser(new PluginFileRecord("X", "", new string('B', 64))));
    }

    [Fact]
    public void A_name_cannot_inject_a_line_into_the_trust_list()
    {
        var policy = PluginTrustPolicy.ForInstall(BaseDir, UserDir, unverifiedAllowed: false);
        var evil = new string('C', 64);
        policy.TrustByUser(new PluginFileRecord("Nice\n" + evil + " # sneaky", "", new string('D', 64)));

        var next = PluginTrustPolicy.ForInstall(BaseDir, UserDir, unverifiedAllowed: false);
        Assert.DoesNotContain(evil, next.TrustedSha256);
        Assert.Single(next.TrustedByUser);
    }

    [Fact]
    public void The_switch_loads_unchecked_and_records_what_it_let_through()
    {
        OnePlugin();
        var policy = PluginTrustPolicy.ForInstall(BaseDir, UserDir, unverifiedAllowed: true);
        Load(policy, PluginDir);

        Assert.True(policy.UnverifiedAllowedBySwitch);
        Assert.Single(policy.LoadedUnverified);
        Assert.Empty(policy.Refused);
    }

    // ── What startup says ───────────────────────────────────────────────────

    private static PluginTrustPolicy WithRefused(params string[] names)
    {
        var policy = new PluginTrustPolicy { RequireTrusted = true };
        int i = 0;
        foreach (var n in names)
            policy.RecordRefused($"/p/AccessibleTrader.Plugins.{n}.dll", (i++).ToString("X64"));
        return policy;
    }

    [Fact]
    public void Startup_names_one_refused_plugin_and_says_where_to_trust_it()
    {
        var said = PluginTrustAnnouncement.Compose(WithRefused("AssetFeed"), userCanTrust: true);
        Assert.Equal("1 plugin was not loaded because you have not trusted it: AssetFeed. To trust it, open Settings, Plugins tab.", said);
    }

    [Fact]
    public void Startup_caps_a_long_refused_list()
    {
        var said = PluginTrustAnnouncement.Compose(WithRefused("A", "B", "C", "D", "E", "F", "G"), userCanTrust: true)!;
        Assert.StartsWith("7 plugins were not loaded because you have not trusted them: A, B, C, D, E and 2 more.", said);
    }

    [Fact]
    public void Startup_warns_about_the_switch_first_and_names_what_loaded_unchecked()
    {
        var policy = PluginTrustPolicy.ForInstall("/nonexistent", null, unverifiedAllowed: true);
        policy.RecordLoadedUnverified("/p/AccessibleTrader.Plugins.AssetFeed.dll", new string('E', 64));

        var said = PluginTrustAnnouncement.Compose(policy, userCanTrust: true)!;
        Assert.StartsWith("Warning: unverified plugins are allowed.", said);
        Assert.EndsWith("Plugins loaded without a check: AssetFeed.", said);
    }

    [Fact]
    public void Startup_is_silent_when_there_is_nothing_to_say_and_on_the_hosted_site()
    {
        Assert.Null(PluginTrustAnnouncement.Compose(new PluginTrustPolicy { RequireTrusted = true }, userCanTrust: true));
        Assert.Null(PluginTrustAnnouncement.Compose(new PluginTrustPolicy { RequireTrusted = false }, userCanTrust: true));
        Assert.Null(PluginTrustAnnouncement.Compose(WithRefused("AssetFeed"), userCanTrust: false));
    }
}

/// <summary>
/// The WebHost serves the local install and the hosted and demo sites from one registration. Only
/// the local install may have a user trust list: on a shared server "trust this plugin" would be one
/// visitor deciding what runs for everyone.
/// </summary>
public sealed class WebHostPluginTrustRegistrationTests
{
    private static PluginTrustPolicy Resolve(HostMode mode)
    {
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton(services, new DemoPolicy(mode));
        AccessibleTrader.WebHost.ServiceCollectionExtensions.AddAccessibleTraderWebHostServices(services);
        using var sp = Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(services);
        return Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.GetRequiredService<PluginTrustPolicy>(sp);
    }

    [Theory]
    [InlineData(HostMode.Hosted)]
    [InlineData(HostMode.Demo)]
    public void The_hosted_and_demo_sites_have_no_user_trust_list(HostMode mode)
    {
        var policy = Resolve(mode);
        Assert.Null(policy.UserManifestPath);
        Assert.True(policy.RequireTrusted);
    }

    [Fact]
    public void A_local_install_has_one_in_the_data_folder()
    {
        var policy = Resolve(HostMode.Full);
        Assert.Equal(Path.Combine(PlatformPaths.AppDataRoot(), PluginTrustPolicy.UserManifestFileName), policy.UserManifestPath);
    }
}
