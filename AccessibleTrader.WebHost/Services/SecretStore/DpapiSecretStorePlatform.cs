using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace AccessibleTrader.WebHost.Services.SecretStore
{
    /// <summary>
    /// Windows DPAPI, CurrentUser scope. DPAPI encrypts but does not store, so each secret is a
    /// <c>{hash}.dpapi</c> file beside the old <c>.bin</c> files; only this Windows user can decrypt it.
    /// </summary>
    public sealed class DpapiSecretStorePlatform : ISecretStorePlatform
    {
        private readonly string _dir;
        public DpapiSecretStorePlatform(string secretsDir) { _dir = secretsDir; }
        public string Name => "dpapi";
        public bool RequiresOptIn => false;

        public bool IsAvailable()
        {
            if (!OperatingSystem.IsWindows()) return false;
            try
            {
                var probe = ProtectedData.Protect(new byte[] { 1, 2, 3 }, DpapiBackend.Entropy, DataProtectionScope.CurrentUser);
                var back = ProtectedData.Unprotect(probe, DpapiBackend.Entropy, DataProtectionScope.CurrentUser);
                return back.Length == 3 && back[0] == 1;
            }
            catch { return false; }
        }

        public ISecretStoreBackend Create() =>
            OperatingSystem.IsWindows() ? new DpapiBackend(_dir) : throw new PlatformNotSupportedException();

        [SupportedOSPlatform("windows")]
        private sealed class DpapiBackend : ISecretStoreBackend
        {
            internal static readonly byte[] Entropy = Encoding.UTF8.GetBytes("AccessibleTrader.WebHost.Dpapi.v1");
            private readonly string _dir;
            public DpapiBackend(string dir) { _dir = dir; }
            public string Name => "dpapi";
            // Keep the old file for now (rollback safety); turn deletion on once Windows has been heard.
            public bool DeleteOldFileAfterMigration => false;

            private string PathFor(string key) => Path.Combine(_dir, SecretToolCommands.Account(key) + ".dpapi");

            public bool TrySet(string key, string value)
            {
                try
                {
                    var blob = ProtectedData.Protect(Encoding.UTF8.GetBytes(value), Entropy, DataProtectionScope.CurrentUser);
                    Directory.CreateDirectory(_dir);
                    File.WriteAllBytes(PathFor(key), blob);
                    return true;
                }
                catch { return false; }
            }

            public string? Get(string key)
            {
                try
                {
                    var path = PathFor(key);
                    if (!File.Exists(path)) return null;
                    var plain = ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser);
                    return Encoding.UTF8.GetString(plain);
                }
                catch { return null; }
            }

            public void Remove(string key)
            {
                try { var p = PathFor(key); if (File.Exists(p)) File.Delete(p); }
                catch { /* best effort */ }
            }
        }
    }
}
