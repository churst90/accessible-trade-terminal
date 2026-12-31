namespace AccessibleTrader.WebHost.Services.SecretStore
{
    /// <summary>
    /// macOS Keychain through <c>/usr/bin/security -i</c>. Interactive mode reads its commands
    /// from stdin, so the password (<c>-w</c>) never appears in argv. Available only if the
    /// tool exists and a canary add/find/delete round trip succeeds.
    /// </summary>
    internal sealed class MacKeychainPlatform : ISecretStorePlatform
    {
        private const string Tool = "/usr/bin/security";
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
        // `security -i` is line-oriented; a very long line is refused, so a big value uses the files.
        private const int MaxEncodedLength = 2000;

        public string Name => "keychain";
        public bool RequiresOptIn => true;

        public bool IsAvailable()
        {
            if (!OperatingSystem.IsMacOS() || !File.Exists(Tool)) return false;
            var canary = new MacKeychainBackend();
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

        public ISecretStoreBackend Create() => new MacKeychainBackend();

        private sealed class MacKeychainBackend : ISecretStoreBackend
        {
            public string Name => "keychain";
            public bool DeleteOldFileAfterMigration => false;

            public bool TrySet(string key, string value)
            {
                if (SecretToolCommands.Encode(value).Length > MaxEncodedLength) return false;
                try { return SecretToolCommands.Run(Tool, SecretToolCommands.MacInteractiveArgs(), SecretToolCommands.MacStoreStdin(key, value), Timeout).ExitCode == 0; }
                catch { return false; }
            }

            public string? Get(string key)
            {
                try
                {
                    var (code, output) = SecretToolCommands.Run(Tool, SecretToolCommands.MacFindArgs(key), null, Timeout);
                    return code == 0 ? SecretToolCommands.Decode(output) : null;
                }
                catch { return null; }
            }

            public void Remove(string key)
            {
                try { SecretToolCommands.Run(Tool, SecretToolCommands.MacDeleteArgs(key), null, Timeout); }
                catch { /* best effort */ }
            }
        }
    }
}
