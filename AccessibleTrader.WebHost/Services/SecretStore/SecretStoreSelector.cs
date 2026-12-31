namespace AccessibleTrader.WebHost.Services.SecretStore
{
    /// <summary>
    /// Chooses the OS secret store, or none. None means "use the DataProtection files", which is
    /// the fail-safe: any doubt, any exception, or the environment switch gives the files.
    /// </summary>
    public static class SecretStoreSelector
    {
        /// <summary>
        /// <c>file</c> forces the DataProtection files everywhere (the test assembly sets it).
        /// <c>os</c> turns on the opt-in stores (Linux Secret Service, macOS Keychain). Unset: Windows
        /// DPAPI is used, Linux and macOS use the files.
        /// </summary>
        public const string EnvVariable = "ACCESSIBLETRADER_SECRET_STORE";

        /// <summary>Testable core: first candidate whose probe says available wins; otherwise null.</summary>
        public static ISecretStoreBackend? Select(IEnumerable<ISecretStorePlatform> candidates,
            Func<string, string?> getEnv, ILogger? logger = null)
        {
            var forced = getEnv(EnvVariable)?.Trim();
            var optIn = string.Equals(forced, "os", StringComparison.OrdinalIgnoreCase);
            if (string.Equals(forced, "file", StringComparison.OrdinalIgnoreCase))
            {
                logger?.LogInformation("Secret store: {Variable}=file, using the DataProtection files.", EnvVariable);
                return null;
            }

            foreach (var candidate in candidates)
            {
                try
                {
                    if (candidate.RequiresOptIn && !optIn) continue;   // never probed: no prompt, no canary
                    if (!candidate.IsAvailable()) continue;
                    var backend = candidate.Create();
                    logger?.LogInformation("Secret store: using {Backend}.", backend.Name);
                    return backend;
                }
                catch (Exception ex)
                {
                    // Message only, never the exception text of a store call (could echo input).
                    logger?.LogWarning("Secret store {Candidate} could not start ({Type}); using the DataProtection files.",
                        candidate.Name, ex.GetType().Name);
                }
            }
            logger?.LogInformation("Secret store: none in use, using the DataProtection files.");
            return null;
        }

        /// <summary>Production entry: the current platform's store, or null.</summary>
        public static ISecretStoreBackend? SelectForCurrentPlatform(string secretsDir, ILogger? logger = null) =>
            Select(DefaultCandidates(secretsDir), Environment.GetEnvironmentVariable, logger);

        internal static IEnumerable<ISecretStorePlatform> DefaultCandidates(string secretsDir)
        {
            if (OperatingSystem.IsWindows()) yield return new DpapiSecretStorePlatform(secretsDir);
            else if (OperatingSystem.IsMacOS()) yield return new MacKeychainPlatform();
            else if (OperatingSystem.IsLinux()) yield return new LinuxSecretServicePlatform();
        }
    }
}
