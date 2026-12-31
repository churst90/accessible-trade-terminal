namespace AccessibleTrader.WebHost.Services.SecretStore
{
    /// <summary>
    /// Linux Secret Service through the <c>secret-tool</c> program (libsecret). The password
    /// goes in on stdin, never in argv. Available only with a D-Bus session bus, the tool on
    /// PATH, and a canary store/lookup/clear that succeeds; anything else is "not available".
    /// </summary>
    internal sealed class LinuxSecretServicePlatform : ISecretStorePlatform
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
        private string? _tool;

        public string Name => "secret-service";
        public bool RequiresOptIn => true;

        public bool IsAvailable()
        {
            if (!OperatingSystem.IsLinux()) return false;
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DBUS_SESSION_BUS_ADDRESS"))) return false;
            _tool = SecretToolCommands.FindOnPath("secret-tool", Environment.GetEnvironmentVariable("PATH"));
            if (_tool == null) return false;
            var canary = new LinuxSecretServiceBackend(_tool);
            const string key = "probe/canary";
            const string value = "ok";
            try
            {
                if (!canary.TrySet(key, value)) return false;
                var ok = canary.Get(key) == value;
                canary.Remove(key);
                return ok;
            }
            catch { return false; }
        }

        public ISecretStoreBackend Create() => new LinuxSecretServiceBackend(_tool!);

        private sealed class LinuxSecretServiceBackend : ISecretStoreBackend
        {
            private readonly string _tool;
            public LinuxSecretServiceBackend(string tool) { _tool = tool; }
            public string Name => "secret-service";
            public bool DeleteOldFileAfterMigration => false;

            public bool TrySet(string key, string value)
            {
                try { return SecretToolCommands.Run(_tool, SecretToolCommands.LinuxStoreArgs(key), SecretToolCommands.LinuxStoreStdin(value), Timeout).ExitCode == 0; }
                catch { return false; }
            }

            public string? Get(string key)
            {
                try
                {
                    var (code, output) = SecretToolCommands.Run(_tool, SecretToolCommands.LinuxLookupArgs(key), null, Timeout);
                    return code == 0 ? SecretToolCommands.Decode(output) : null;
                }
                catch { return null; }
            }

            public void Remove(string key)
            {
                try { SecretToolCommands.Run(_tool, SecretToolCommands.LinuxClearArgs(key), null, Timeout); }
                catch { /* best effort */ }
            }
        }
    }
}
