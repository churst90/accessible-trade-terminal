using AccessibleTrader.Core.Services;
using AccessibleTrader.Core.Services.Trading;
using AccessibleTrader.WebHost.Services;
using AccessibleTrader.WebHost.Services.Sharing;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AccessibleTrader.WebHost.Account
{
    /// <summary>
    /// What deleting an account removes, in one place, for the two ways it is asked: the account
    /// page's own form (without single sign-on) and the central site's "account deleted" call
    /// (with it, <see cref="SsoEndpoints.AccountDeletedPath"/>). The page interleaves its own
    /// sign-out and audit between the steps, so they are separate calls, in this order:
    /// <see cref="SafeFolder"/> (prove the folder first), <see cref="RemoveRowAsync"/>,
    /// <see cref="RemoveFolder"/>.
    /// </summary>
    internal static class AccountDeletion
    {
        // Ids removed lately. The sign-in cookie of a deleted user is refused on its next request
        // (AccountsServiceExtensions), not at the security-stamp re-check minutes later. Pruned after a
        // day; by then the stamp check has long since refused the cookie.
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> _deleted = new(StringComparer.Ordinal);

        public static bool WasDeleted(string? userId) => userId != null && _deleted.ContainsKey(userId);

        internal static void MarkDeleted(string userId)
        {
            var cutoff = DateTime.UtcNow.AddDays(-1);
            foreach (var kv in _deleted) if (kv.Value < cutoff) _deleted.TryRemove(kv.Key, out _);
            _deleted[userId] = DateTime.UtcNow;
        }

        /// <summary>The data root accounts are stored under (Accounts:DataRoot, else the platform default).</summary>
        public static string DataRoot(IConfiguration config) =>
            string.IsNullOrWhiteSpace(config["Accounts:DataRoot"])
                ? new WebHostPathService().AppDataDirectory
                : config["Accounts:DataRoot"]!;

        /// <summary>
        /// The user's data folder when it is provably inside {dataRoot}/users; null otherwise.
        /// Refusing before anything is touched is the only safe failure: deleting the Identity
        /// row and then finding the path wrong would strand the data with no owner.
        /// </summary>
        public static string? SafeFolder(string dataRoot, string folder, ILogger log)
        {
            if (AccountDataFolderGuard.IsSafeUserFolder(dataRoot, folder, out var full)) return full;
            log.LogError(
                "Refusing to delete account data at {Folder}: it is not inside {UsersRoot}/users or is the anon folder.",
                folder, dataRoot);
            return null;
        }

        /// <summary>
        /// Stops everything the process holds for the user, then deletes the Identity row. Live
        /// circuits end at their next re-check (the user no longer exists), and the shared links
        /// the user had running are stopped so none outlives its owner.
        /// </summary>
        public static async Task<IdentityResult> RemoveRowAsync(
            UserManager<AppUser> users, PaperAccountHub paper, QuickTradeEquityHub equity,
            SharedChartHub? shares, AppUser user, AuthDbContext authDb, TimeProvider time)
        {
            paper.Evict(user.Id);
            equity.Evict(user.Id);
            WebHostBrowserCircuitHandler.ForgetUser(user.Id);
            if (shares != null)
                foreach (var id in shares.SharesOf(user.Id).ToList())
                    shares.Stop(user.Id, id);
            // The hosted alert monitor is NOT touched from here: its maps are plain
            // dictionaries owned by its poll loop, and its next poll drops any user whose
            // folder is gone (PollOnceAsync's stale-user sweep).

            // Every signed-in desktop app is signed out and the relay is told to drop this user's shares,
            // in one transaction with the delete (the user store shares this context): either the account
            // goes with its notice and its devices signed out, or none of it is written. The sign-out is
            // a direct update, because EF turns a tracked device's change into nothing once the row is
            // deleted. The delivery service sends the notice later.
            var now = time.GetUtcNow();
            await using var tx = await authDb.Database.BeginTransactionAsync();
            await authDb.DeviceSessions.Where(d => d.UserId == user.Id && d.RevokedUtc == null)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.RevokedUtc, now));
            var notice = new RelayOutboxRow
            {
                Kind = RelayOutboxService.RevokeUserKind,
                Payload = System.Text.Json.JsonSerializer.Serialize(new { userId = user.Id, deleteShares = true }),
                CreatedUtc = now,
            };
            authDb.RelayOutbox.Add(notice);

            var result = await users.DeleteAsync(user);
            if (result.Succeeded)
            {
                await tx.CommitAsync();
                MarkDeleted(user.Id);
            }
            else
            {
                // Nothing is kept; do not let a later save on this context write the notice.
                await tx.RollbackAsync();
                authDb.Entry(notice).State = EntityState.Detached;
            }
            return result;
        }

        /// <summary>Deletes the folder already proven safe; a failure is logged, the account is gone anyway.</summary>
        public static void RemoveFolder(string fullFolder, string userId, ILogger log)
        {
            try
            {
                if (Directory.Exists(fullFolder)) Directory.Delete(fullFolder, recursive: true);
            }
            catch (Exception ex)
            {
                log.LogError(ex, "Account {User} was deleted but its data folder {Folder} could not be removed.",
                    userId, fullFolder);
            }
        }
    }
}
