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
        bool IsAvailable();
        ISecretStoreBackend Create();
    }
}
