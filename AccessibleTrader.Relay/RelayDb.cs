using System.Security.Cryptography;
using System.Text;
using Microsoft.Data.Sqlite;

namespace AccessibleTrader.Relay
{
    /// <summary>
    /// relay.db: the relay's own SQLite file under <c>Relay:DataRoot</c>. The relay never opens the
    /// website's account database. Today it holds the notices it has received and the users they revoked;
    /// the share tables are made now so the next slice (share rooms) builds on a settled schema.
    ///
    /// <para>
    /// Tables: <c>RelayNotices</c> (one row per notice number, with a hash of its body so a resend is
    /// recognised and a reused number with different content is not), <c>RelaySeenSignatures</c> (the
    /// replay memory, kept a little longer than the timestamp window), <c>RelayRevokedUsers</c> (accounts
    /// deleted; <c>SharesDeleted</c> is 0 until the share rooms slice clears their shares),
    /// <c>RelayShares</c> and <c>RelayShareChanges</c> (empty until then). The schema version is
    /// <c>PRAGMA user_version</c>; a file from a newer relay is refused rather than guessed at.
    /// </para>
    /// </summary>
    public sealed partial class RelayDb
    {
        public const int SchemaVersion = 2;
        private readonly string _connectionString;

        public RelayDb(RelayOptions options)
        {
            if (string.IsNullOrWhiteSpace(options.DataRoot))
                throw new InvalidOperationException("Relay:DataRoot is not set.");
            Directory.CreateDirectory(options.DataRoot);
            _connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = Path.Combine(options.DataRoot, "relay.db"),
                Pooling = false,
            }.ToString();
            Migrate();
        }

        private SqliteConnection Open()
        {
            var c = new SqliteConnection(_connectionString);
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "PRAGMA busy_timeout=5000; PRAGMA foreign_keys=ON;";
            cmd.ExecuteNonQuery();
            return c;
        }

        private void Migrate()
        {
            using var c = Open();
            long version = Scalar(c, "PRAGMA user_version");
            if (version > SchemaVersion)
                throw new InvalidOperationException("relay.db was made by a newer relay; refusing to open it.");
            if (version == SchemaVersion) return;
            Exec(c, null, "PRAGMA journal_mode=WAL");
            using var tx = c.BeginTransaction();
            Exec(c, tx, """
                CREATE TABLE IF NOT EXISTS RelayNotices (
                    NoticeId TEXT NOT NULL PRIMARY KEY,
                    Kind TEXT NOT NULL,
                    BodyHash TEXT NOT NULL,
                    ReceivedUtc INTEGER NOT NULL);
                CREATE TABLE IF NOT EXISTS RelaySeenSignatures (
                    Signature TEXT NOT NULL PRIMARY KEY,
                    SeenUtc INTEGER NOT NULL);
                CREATE TABLE IF NOT EXISTS RelayRevokedUsers (
                    UserId TEXT NOT NULL PRIMARY KEY,
                    RevokedUtc INTEGER NOT NULL,
                    NoticeId TEXT NOT NULL,
                    DeleteShares INTEGER NOT NULL,
                    SharesDeleted INTEGER NOT NULL DEFAULT 0);
                CREATE TABLE IF NOT EXISTS RelayRevokedDevices (
                    DeviceId TEXT NOT NULL PRIMARY KEY,
                    UserId TEXT NOT NULL,
                    RevokedUtc INTEGER NOT NULL);
                CREATE TABLE IF NOT EXISTS RelayShares (
                    Id TEXT NOT NULL PRIMARY KEY,
                    OwnerUserId TEXT NOT NULL,
                    OwnerName TEXT NOT NULL,
                    RecipeJson TEXT NOT NULL,
                    SnapshotJson TEXT NOT NULL,
                    CreatedUtc INTEGER NOT NULL,
                    ChangedUtc INTEGER NOT NULL,
                    StoppedUtc INTEGER NULL,
                    TakenDown INTEGER NOT NULL DEFAULT 0,
                    OwnerOnline INTEGER NOT NULL DEFAULT 0);
                CREATE INDEX IF NOT EXISTS IX_RelayShares_Owner ON RelayShares(OwnerUserId);
                CREATE TABLE IF NOT EXISTS RelayShareChanges (
                    ShareId TEXT NOT NULL,
                    Seq INTEGER NOT NULL,
                    AtUtc INTEGER NOT NULL,
                    Line TEXT NOT NULL,
                    PRIMARY KEY (ShareId, Seq));
                """);
            Exec(c, tx, $"PRAGMA user_version={SchemaVersion}");
            tx.Commit();
        }

        /// <summary>Whether <paramref name="userId"/>'s account was deleted (so no token of theirs is good).</summary>
        public bool IsRevoked(string userId)
        {
            using var c = Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM RelayRevokedUsers WHERE UserId=$u";
            cmd.Parameters.AddWithValue("$u", userId);
            return cmd.ExecuteScalar() != null;
        }

        public enum NoticeOutcome { Recorded, Duplicate, Replay }

        /// <summary>
        /// Takes in one verified notice. A signature seen before is a <see cref="NoticeOutcome.Replay"/> and
        /// changes nothing. A notice number already recorded with the same kind and body is a
        /// <see cref="NoticeOutcome.Duplicate"/> (the website's own resend after a lost answer) and also
        /// changes nothing. Otherwise <paramref name="apply"/> runs in the same transaction and the notice
        /// is <see cref="NoticeOutcome.Recorded"/>.
        /// </summary>
        public NoticeOutcome Accept(string signature, string noticeId, string kind, string body, DateTimeOffset now,
            Action<SqliteConnection, SqliteTransaction> apply)
        {
            long nowSec = now.ToUnixTimeSeconds();
            string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(body)));
            using var c = Open();
            using var tx = c.BeginTransaction(deferred: false);

            // Forget old signatures; one a bit older than the timestamp window can no longer pass the window check.
            long keepFrom = nowSec - (long)(AccessibleTrader.Sharing.Contracts.RelayNotice.Window.TotalSeconds * 2);
            using (var purge = c.CreateCommand())
            {
                purge.Transaction = tx;
                purge.CommandText = "DELETE FROM RelaySeenSignatures WHERE SeenUtc < $k";
                purge.Parameters.AddWithValue("$k", keepFrom);
                purge.ExecuteNonQuery();
            }

            using (var seen = c.CreateCommand())
            {
                seen.Transaction = tx;
                seen.CommandText = "INSERT OR IGNORE INTO RelaySeenSignatures(Signature, SeenUtc) VALUES($s,$t)";
                seen.Parameters.AddWithValue("$s", signature.ToLowerInvariant());
                seen.Parameters.AddWithValue("$t", nowSec);
                if (seen.ExecuteNonQuery() == 0) { tx.Rollback(); return NoticeOutcome.Replay; }
            }

            using (var known = c.CreateCommand())
            {
                known.Transaction = tx;
                known.CommandText = "SELECT Kind, BodyHash FROM RelayNotices WHERE NoticeId=$n";
                known.Parameters.AddWithValue("$n", noticeId);
                using var r = known.ExecuteReader();
                if (r.Read() && r.GetString(0) == kind && r.GetString(1) == hash)
                {
                    r.Close();
                    tx.Commit();   // keeps the new signature, so this resend cannot itself be replayed
                    return NoticeOutcome.Duplicate;
                }
            }

            apply(c, tx);
            using (var note = c.CreateCommand())
            {
                note.Transaction = tx;
                note.CommandText = "INSERT OR REPLACE INTO RelayNotices(NoticeId, Kind, BodyHash, ReceivedUtc) VALUES($n,$k,$h,$t)";
                note.Parameters.AddWithValue("$n", noticeId);
                note.Parameters.AddWithValue("$k", kind);
                note.Parameters.AddWithValue("$h", hash);
                note.Parameters.AddWithValue("$t", nowSec);
                note.ExecuteNonQuery();
            }
            tx.Commit();
            return NoticeOutcome.Recorded;
        }

        /// <summary>Records an account deletion. S8 deletes the user's shares and closes their sockets.</summary>
        public static void RecordRevokedUser(SqliteConnection c, SqliteTransaction tx, string userId, string noticeId,
            bool deleteShares, DateTimeOffset now)
        {
            using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO RelayRevokedUsers(UserId, RevokedUtc, NoticeId, DeleteShares) VALUES($u,$t,$n,$d)
                ON CONFLICT(UserId) DO UPDATE SET DeleteShares = MAX(DeleteShares, excluded.DeleteShares)
                """;
            cmd.Parameters.AddWithValue("$u", userId);
            cmd.Parameters.AddWithValue("$t", now.ToUnixTimeSeconds());
            cmd.Parameters.AddWithValue("$n", noticeId);
            cmd.Parameters.AddWithValue("$d", deleteShares ? 1 : 0);
            cmd.ExecuteNonQuery();
        }

        /// <summary>The user ids recorded as revoked whose shares have not been cleared yet.</summary>
        public IReadOnlyList<string> RevokedUsersAwaitingShareDeletion()
        {
            using var c = Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT UserId FROM RelayRevokedUsers WHERE DeleteShares=1 AND SharesDeleted=0 ORDER BY RevokedUtc";
            using var r = cmd.ExecuteReader();
            var list = new List<string>();
            while (r.Read()) list.Add(r.GetString(0));
            return list;
        }

        private static long Scalar(SqliteConnection c, string sql)
        {
            using var cmd = c.CreateCommand();
            cmd.CommandText = sql;
            return Convert.ToInt64(cmd.ExecuteScalar());
        }

        private static void Exec(SqliteConnection c, SqliteTransaction? tx, string sql)
        {
            using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
    }
}
