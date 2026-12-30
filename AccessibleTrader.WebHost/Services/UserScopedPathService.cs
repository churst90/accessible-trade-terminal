using AccessibleTrader.Core.Services;
using AccessibleTrader.WebHost.Account;

namespace AccessibleTrader.WebHost.Services
{
    /// <summary>
    /// Path service that routes <see cref="IPlatformPathService.AppDataDirectory"/> per
    /// user when hosted accounts are enabled, while keeping <see cref="CacheDirectory"/>
    /// shared (it holds public OHLCV/HTTP data — one cache for everyone is the point).
    ///
    /// When accounts are DISABLED it is byte-for-byte equivalent to the legacy
    /// <see cref="WebHostPathService"/> (one fixed app-data dir), so the local single-user
    /// and --demo modes are completely unaffected.
    ///
    /// <see cref="AppDataDirectory"/> is computed on access (not in the ctor), so it reads
    /// the per-circuit <see cref="ICurrentUser"/> AFTER the circuit handler has set it.
    /// </summary>
    public sealed class UserScopedPathService : IPlatformPathService
    {
        private const string AppFolderName = "AccessibleTrader";

        private readonly ICurrentUser _user;
        private readonly bool _accountsEnabled;
        private readonly string _legacyAppData;   // accounts off → exactly WebHostPathService
        private readonly string _dataRoot;        // accounts on  → {dataRoot}/users/{key}
        private readonly string _cacheDir;        // shared either way

        public UserScopedPathService(ICurrentUser user, bool accountsEnabled, string? dataRoot)
        {
            _user = user;
            _accountsEnabled = accountsEnabled;

            // PlatformPaths guarantees an absolute root — see WebHostPathService for why that
            // is not something GetFolderPath gives you on Unix.
            _legacyAppData = Path.Combine(
                AccessibleTrader.Core.Services.PlatformPaths.LocalAppDataRoot(), AppFolderName);

            _dataRoot = string.IsNullOrWhiteSpace(dataRoot) ? _legacyAppData : dataRoot!;

            // Shared cache: under the data root when accounts are on, else the OS cache root.
            _cacheDir = EnsureDir(_accountsEnabled
                ? Path.Combine(_dataRoot, "cache")
                : Path.Combine(AccessibleTrader.Core.Services.PlatformPaths.LocalCacheRoot(), AppFolderName));
        }

        public string AppDataDirectory
        {
            get
            {
                if (!_accountsEnabled)
                    return EnsureDir(_legacyAppData);

                // A guest's folder sits outside users/ on purpose: everything that walks users/
                // (the leaderboard, the alert monitor that works while you are away) then leaves
                // guests alone without having to be told. GuestDataSweeper clears it.
                if (_user.IsGuest)
                    return EnsureDir(GuestDirectory(_dataRoot, _user.DataKey));

                // A deleted account's folder must never come back: a tab still open after the
                // deletion would otherwise recreate users/{id} on its next save and write the
                // person's charts to disk again. It gets a throwaway folder in the temp area, which
                // nothing else reads, until its circuit ends.
                if (AccountDeletion.WasDeleted(_user.UserId))
                    return Throwaway;

                // Per-user: derive the folder from the immutable id (sanitised), never a
                // user-supplied name — no path traversal, no collisions.
                return EnsureDir(UserDirectory(_dataRoot, _user.DataKey));
            }
        }

        /// <summary>One signed-in user's folder: {dataRoot}/users/{sanitised id}. Not created here.</summary>
        public static string UserDirectory(string dataRoot, string userId) =>
            Path.Combine(dataRoot, "users", Sanitize(userId));

        public string CacheDirectory => _cacheDir;

        /// <summary>The folder that holds every guest's data: {dataRoot}/guests.</summary>
        public static string GuestsRoot(string dataRoot) => Path.Combine(dataRoot, "guests");

        /// <summary>One guest's folder, named by the data key without its "guest-" prefix.</summary>
        public static string GuestDirectory(string dataRoot, string guestDataKey)
        {
            string id = guestDataKey.StartsWith(Account.CurrentUser.GuestPrefix, StringComparison.Ordinal)
                ? guestDataKey[Account.CurrentUser.GuestPrefix.Length..]
                : guestDataKey;
            return Path.Combine(GuestsRoot(dataRoot), Sanitize(id));
        }

        // One folder per process for every deleted account's last writes; the OS clears the temp area.
        private static readonly Lazy<string> _throwaway = new(() =>
            EnsureDir(Path.Combine(Path.GetTempPath(), "att-deleted-" + Guid.NewGuid().ToString("N"))));
        private static string Throwaway => _throwaway.Value;

        private static string Sanitize(string s)
        {
            var clean = new string((s ?? "anon").Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray());
            return string.IsNullOrEmpty(clean) ? "anon" : clean;
        }

        private static string EnsureDir(string path)
        {
            Directory.CreateDirectory(path);
            return path;
        }
    }
}
