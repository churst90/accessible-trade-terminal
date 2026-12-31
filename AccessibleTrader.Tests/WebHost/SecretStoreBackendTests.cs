using AccessibleTrader.Core.Services;
using AccessibleTrader.WebHost.Services;
using AccessibleTrader.WebHost.Services.SecretStore;
using Microsoft.AspNetCore.DataProtection;
using NSubstitute;

namespace AccessibleTrader.Tests.WebHost;

/// <summary>
/// S6: the OS secret store behind <see cref="WebHostSecureStorageService"/>. Only fakes are used. No test
/// here (or anywhere in this assembly, see QuietDesktop) constructs a real Windows, macOS or Linux store,
/// so nothing touches the real keyring or can raise an unlock prompt.
/// </summary>
public class SecretStoreBackendTests : IDisposable
{
    private readonly string _dir = TestTemp.NewDir("atst_secretstore_");
    private readonly IDataProtectionProvider _dp = new EphemeralDataProtectionProvider();

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private IPlatformPathService Paths()
    {
        var p = Substitute.For<IPlatformPathService>();
        p.AppDataDirectory.Returns(_dir);
        return p;
    }

    private WebHostSecureStorageService Make(ISecretStoreBackend? backend) =>
        new(_dp, Paths(), null, backend);

    private string SecretsDir => Path.Combine(_dir, "secrets");

    private sealed class FakeBackend : ISecretStoreBackend
    {
        public Dictionary<string, string> Items { get; } = new();
        public bool RefuseWrites { get; set; }
        public string Name => "fake";
        public bool TrySet(string key, string value) { if (RefuseWrites) return false; Items[key] = value; return true; }
        public string? Get(string key) => Items.TryGetValue(key, out var v) ? v : null;
        public void Remove(string key) => Items.Remove(key);
    }

    private sealed class FakePlatform : ISecretStorePlatform
    {
        public bool Available { get; set; }
        public bool Throws { get; set; }
        public int CreateCalls { get; private set; }
        public readonly FakeBackend Backend = new();
        public string Name => "fake-platform";
        public bool IsAvailable() => Throws ? throw new InvalidOperationException("probe blew up") : Available;
        public ISecretStoreBackend Create() { CreateCalls++; return Backend; }
    }

    private static string? NoEnv(string _) => null;

    // ---- fallback ----

    [Fact]
    public async Task NoBackend_UsesTheDataProtectionFiles_ExactlyAsBefore()
    {
        var sut = Make(null);
        await sut.SetAsync("k", "v1");
        Assert.Equal("v1", await sut.GetAsync("k"));
        Assert.Single(Directory.GetFiles(SecretsDir, "*.bin"));
        sut.Remove("k");
        Assert.Null(await sut.GetAsync("k"));
        Assert.Empty(Directory.GetFiles(SecretsDir));
    }

    [Fact]
    public async Task BackendThatRefusesAWrite_FallsBackToTheFile_AndDoesNotLetAStaleStoreValueShadowIt()
    {
        var backend = new FakeBackend();
        var sut = Make(backend);
        await sut.SetAsync("k", "old");
        Assert.Equal("old", backend.Items["k"]);

        backend.RefuseWrites = true;
        await sut.SetAsync("k", "new");

        Assert.Equal("new", await sut.GetAsync("k"));
        Assert.Single(Directory.GetFiles(SecretsDir, "*.bin"));
    }

    // ---- a present backend is used ----

    [Fact]
    public async Task PresentBackend_IsUsedForSetGetAndRemove_AndNoFileIsWritten()
    {
        var backend = new FakeBackend();
        var sut = Make(backend);

        await sut.SetAsync("api-key/x", "secret-1");
        Assert.Equal("secret-1", backend.Items["api-key/x"]);
        Assert.Empty(Directory.GetFiles(SecretsDir));
        Assert.Equal("secret-1", await sut.GetAsync("api-key/x"));

        sut.Remove("api-key/x");
        Assert.Empty(backend.Items);
        Assert.Null(await sut.GetAsync("api-key/x"));
    }

    // ---- old files stay readable ----

    [Fact]
    public async Task SecretsSavedInTheOldFiles_AreStillReadable_WhenABackendAppears_AndAreMigrated()
    {
        await Make(null).SetAsync("schwab/refresh", "old-secret");
        Assert.Single(Directory.GetFiles(SecretsDir, "*.bin"));

        var backend = new FakeBackend();
        var sut = Make(backend);

        Assert.Equal("old-secret", await sut.GetAsync("schwab/refresh"));
        // migrated: now in the store, and the file is gone
        Assert.Equal("old-secret", backend.Items["schwab/refresh"]);
        Assert.Empty(Directory.GetFiles(SecretsDir));
        Assert.Equal("old-secret", await sut.GetAsync("schwab/refresh"));
    }

    [Fact]
    public async Task OldFile_IsKept_WhenTheBackendCannotTakeTheMigration()
    {
        await Make(null).SetAsync("k", "old-secret");
        var backend = new FakeBackend { RefuseWrites = true };
        var sut = Make(backend);

        Assert.Equal("old-secret", await sut.GetAsync("k"));
        Assert.Single(Directory.GetFiles(SecretsDir, "*.bin"));
    }

    [Fact]
    public async Task Remove_AlsoDeletesTheOldFile_SoARemovedSecretDoesNotComeBack()
    {
        await Make(null).SetAsync("k", "old");
        var sut = Make(new FakeBackend { RefuseWrites = true });   // migration cannot happen, file stays
        sut.Remove("k");
        Assert.Null(await sut.GetAsync("k"));
        Assert.Empty(Directory.GetFiles(SecretsDir));
    }

    // ---- selector ----

    [Fact]
    public void Selector_PicksThePlatformBackend_OnlyWhenTheProbeSaysAvailable()
    {
        var no = new FakePlatform { Available = false };
        Assert.Null(SecretStoreSelector.Select(new[] { no }, NoEnv));
        Assert.Equal(0, no.CreateCalls);   // the real backend is never even constructed

        var yes = new FakePlatform { Available = true };
        Assert.Same(yes.Backend, SecretStoreSelector.Select(new[] { yes }, NoEnv));
        Assert.Equal(1, yes.CreateCalls);
    }

    [Fact]
    public void Selector_FailsSafeToTheFiles_WhenTheProbeThrows_OrThereAreNoCandidates()
    {
        var boom = new FakePlatform { Available = true, Throws = true };
        Assert.Null(SecretStoreSelector.Select(new[] { boom }, NoEnv));
        Assert.Equal(0, boom.CreateCalls);
        Assert.Null(SecretStoreSelector.Select(Array.Empty<ISecretStorePlatform>(), NoEnv));
    }

    [Theory]
    [InlineData("file")]
    [InlineData("FILE")]
    [InlineData(" file ")]
    public void Selector_EnvSwitch_ForcesTheFiles_EvenWhenAStoreIsAvailable(string value)
    {
        var yes = new FakePlatform { Available = true };
        var picked = SecretStoreSelector.Select(new[] { yes },
            name => name == SecretStoreSelector.EnvVariable ? value : null);
        Assert.Null(picked);
        Assert.Equal(0, yes.CreateCalls);
    }

    [Fact]
    public void TestAssembly_ForcesTheFileFallback_SoNoHostThisSuiteStartsTouchesARealStore()
    {
        Assert.Equal("file", Environment.GetEnvironmentVariable(SecretStoreSelector.EnvVariable));
    }

    // ---- no secret on a command line ----

    [Fact]
    public void LinuxAndMacCommands_PutTheSecretInStdin_NeverInArguments()
    {
        const string secret = "s3cr3t value with spaces";
        var encoded = SecretToolCommands.Encode(secret);

        var argvSets = new[]
        {
            SecretToolCommands.LinuxStoreArgs("k"), SecretToolCommands.LinuxLookupArgs("k"), SecretToolCommands.LinuxClearArgs("k"),
            SecretToolCommands.MacInteractiveArgs(), SecretToolCommands.MacFindArgs("k"), SecretToolCommands.MacDeleteArgs("k"),
        };
        foreach (var args in argvSets)
            foreach (var a in args)
            {
                Assert.DoesNotContain(secret, a);
                Assert.DoesNotContain(encoded, a);
            }

        Assert.Equal(encoded, SecretToolCommands.LinuxStoreStdin(secret));
        Assert.Contains(encoded, SecretToolCommands.MacStoreStdin("k", secret));
        Assert.Equal(secret, SecretToolCommands.Decode(encoded + "\n"));
    }
}
