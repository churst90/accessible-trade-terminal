namespace AccessibleTrader.WebHost.Services.SecretStore
{
    /// <summary>
    /// Chooses the OS secret store, or none. None means "use the DataProtection files", which is
    /// the fail-safe: any doubt, any exception, or the environment switch gives the files.
    /// </summary>
    public static class SecretStoreSelector
    {
        /// <summary>
        /// Set to <c>file</c> to force the DataProtection-file fallback (a Linux machine with no
        /// keyring, or a user who wants the old behaviour). The test assembly sets it.
        /// </summary>
        public const string EnvVariable = "ACCESSIBLETRADER_SECRET_STORE";

        /// <summary>Testable core: first candidate whose probe says available wins; otherwise null.</summary>
        public static ISecretStoreBackend? Select(IEnumerable<ISecretStorePlatform> candidates,
            Func<string, string?> getEnv, ILogger? logger = null)
        {
            var forced = getEnv(EnvVariable);
            if (string.Equals(forced?.Trim(), "file", StringComparison.OrdinalIgnoreCase))
            {
                logger?.LogInformation("Secret store: {Variable}=file, using the DataProtection files.", EnvVariable);
                return null;
            }

            foreach (var candidate in candidates)
            {
                try
                {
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
            logger?.LogInformation("Secret store: none available, using the DataProtection files.");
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
