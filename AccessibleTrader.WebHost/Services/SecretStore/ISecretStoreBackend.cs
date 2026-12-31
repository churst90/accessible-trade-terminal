namespace AccessibleTrader.WebHost.Services.SecretStore
{
    /// <summary>
    /// One operating-system secret store (Windows DPAPI, macOS Keychain, Linux Secret Service).
    /// Every method is best-effort and never throws: a failure is reported as <c>false</c> or
    /// <c>null</c> so <see cref="WebHostSecureStorageService"/> can fall back to its files.
    /// Implementations must never write a secret to a command line, a log or an exception message.
    /// </summary>
    public interface ISecretStoreBackend
    {
        /// <summary>Short name for the log, for example "secret-service". Never a secret.</summary>
        string Name { get; }

        /// <summary>
        /// True when an old DataProtection file may be deleted once its value is copied here and read
        /// back. False for the unproven opt-in stores: the file stays as the fallback so a locked or
        /// missing keyring, or an older build, loses nothing.
        /// </summary>
        bool DeleteOldFileAfterMigration { get; }

        /// <summary>Stores <paramref name="value"/> under <paramref name="key"/>. False if the store refused.</summary>
        bool TrySet(string key, string value);

        /// <summary>The stored value, or null when the key is absent or the store failed.</summary>
        string? Get(string key);

        /// <summary>Deletes the key. Removing an absent key is not a failure.</summary>
        void Remove(string key);
    }

    /// <summary>
    /// A platform's probe plus a lazy factory. <see cref="IsAvailable"/> must be cheap to reason about
    /// and must answer false when unsure; <see cref="Create"/> is only called after it answered true,
    /// so the real backend is never constructed on a machine without the store (or in a test).
    /// </summary>
    public interface ISecretStorePlatform
    {
        string Name { get; }

        /// <summary>True for stores that are off unless <c>ACCESSIBLETRADER_SECRET_STORE=os</c> (Linux, macOS).
        /// Their probe is not even called without it, so nothing prompts at startup.</summary>
        bool RequiresOptIn { get; }
        bool IsAvailable();
        ISecretStoreBackend Create();
    }
}
