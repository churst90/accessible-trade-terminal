using Microsoft.Data.Sqlite;

namespace AccessibleTrader.Relay
{
    /// <summary>A share's row without its (large) snapshot.</summary>
    public sealed record ShareRow(string Id, string OwnerUserId, string OwnerName, long CreatedUtc, long ChangedUtc, bool OwnerOnline);

    /// <summary>A share's row with its recipe and snapshot, and its update log.</summary>
    public sealed record ShareFull(ShareRow Row, string RecipeJson, string SnapshotJson, IReadOnlyList<(long At, string Line)> Log);

    public sealed partial class RelayDb
    {
        // A share is live only while it was neither stopped nor taken down. Every read that lets someone
        // act on a share and every write goes through this condition, so an id that ended is never live
        // again: there is no statement here that clears StoppedUtc or TakenDown.
        private const string Live = "StoppedUtc IS NULL AND TakenDown=0";

        public bool IsDeviceRevoked(string deviceId)
        {
            using var c = Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT 1 FROM RelayRevokedDevices WHERE DeviceId=$d";
            cmd.Parameters.AddWithValue("$d", deviceId);
            return cmd.ExecuteScalar() != null;
        }

        public static void RecordRevokedDevice(SqliteConnection c, SqliteTransaction tx, string userId, string deviceId, DateTimeOffset now)
        {
            using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT OR IGNORE INTO RelayRevokedDevices(DeviceId, UserId, RevokedUtc) VALUES($d,$u,$t)";
            cmd.Parameters.AddWithValue("$d", deviceId);
            cmd.Parameters.AddWithValue("$u", userId);
            cmd.Parameters.AddWithValue("$t", now.ToUnixTimeSeconds());
            cmd.ExecuteNonQuery();
        }

        /// <summary>Remembers a signature for the replay check. False when it was seen already.</summary>
        public bool RememberSignature(string signature, DateTimeOffset now)
        {
            long nowSec = now.ToUnixTimeSeconds();
            using var c = Open();
            using var tx = c.BeginTransaction(deferred: false);
            using (var purge = c.CreateCommand())
            {
                purge.Transaction = tx;
                purge.CommandText = "DELETE FROM RelaySeenSignatures WHERE SeenUtc < $k";
                purge.Parameters.AddWithValue("$k", nowSec - (long)(AccessibleTrader.Sharing.Contracts.RelayNotice.Window.TotalSeconds * 2));
                purge.ExecuteNonQuery();
            }
            using var seen = c.CreateCommand();
            seen.Transaction = tx;
            seen.CommandText = "INSERT OR IGNORE INTO RelaySeenSignatures(Signature, SeenUtc) VALUES($s,$t)";
            seen.Parameters.AddWithValue("$s", signature.ToLowerInvariant());
            seen.Parameters.AddWithValue("$t", nowSec);
            bool fresh = seen.ExecuteNonQuery() == 1;
            tx.Commit();
            return fresh;
        }

        /// <summary>The relay just started, so no owner is connected.</summary>
        public void ClearOnline()
        {
            using var c = Open();
            Exec(c, null, "UPDATE RelayShares SET OwnerOnline=0 WHERE OwnerOnline<>0");
        }

        public int CountLive(string ownerUserId)
        {
            using var c = Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = $"SELECT COUNT(*) FROM RelayShares WHERE OwnerUserId=$o AND {Live}";
            cmd.Parameters.AddWithValue("$o", ownerUserId);
            return Convert.ToInt32(cmd.ExecuteScalar());
        }

        public IReadOnlyList<ShareRow> LiveOf(string ownerUserId)
        {
            using var c = Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = $"SELECT Id, OwnerUserId, OwnerName, CreatedUtc, ChangedUtc, OwnerOnline FROM RelayShares WHERE OwnerUserId=$o AND {Live} ORDER BY CreatedUtc, Id";
            cmd.Parameters.AddWithValue("$o", ownerUserId);
            return ReadRows(cmd);
        }

        /// <summary>The live share with this id, or null (no such id, stopped, taken down, or deleted).</summary>
        public ShareRow? FindLive(string id)
        {
            using var c = Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = $"SELECT Id, OwnerUserId, OwnerName, CreatedUtc, ChangedUtc, OwnerOnline FROM RelayShares WHERE Id=$i AND {Live}";
            cmd.Parameters.AddWithValue("$i", id);
            return ReadRows(cmd).FirstOrDefault();
        }

        /// <summary>The live share with its recipe, snapshot and log, read in one transaction.</summary>
        public ShareFull? ReadLive(string id, int logLines)
        {
            using var c = Open();
            using var tx = c.BeginTransaction();
            using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = $"SELECT Id, OwnerUserId, OwnerName, CreatedUtc, ChangedUtc, OwnerOnline, RecipeJson, SnapshotJson FROM RelayShares WHERE Id=$i AND {Live}";
            cmd.Parameters.AddWithValue("$i", id);
            ShareRow row; string recipe, snapshot;
            using (var r = cmd.ExecuteReader())
            {
                if (!r.Read()) return null;
                row = new ShareRow(r.GetString(0), r.GetString(1), r.GetString(2), r.GetInt64(3), r.GetInt64(4), r.GetInt64(5) != 0);
                recipe = r.GetString(6); snapshot = r.GetString(7);
            }
            var log = new List<(long, string)>();
            using var lc = c.CreateCommand();
            lc.Transaction = tx;
            lc.CommandText = "SELECT AtUtc, Line FROM (SELECT Seq, AtUtc, Line FROM RelayShareChanges WHERE ShareId=$i ORDER BY Seq DESC LIMIT $n) ORDER BY Seq";
            lc.Parameters.AddWithValue("$i", id);
            lc.Parameters.AddWithValue("$n", logLines);
            using (var r = lc.ExecuteReader())
                while (r.Read()) log.Add((r.GetInt64(0), r.GetString(1)));
            return new ShareFull(row, recipe, snapshot, log);
        }

        public void InsertShare(string id, string ownerUserId, string ownerName, string recipeJson, string snapshotJson,
            DateTimeOffset now, bool ownerOnline, string startLine)
        {
            long t = now.ToUnixTimeMilliseconds();
            using var c = Open();
            using var tx = c.BeginTransaction();
            using (var cmd = c.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO RelayShares(Id, OwnerUserId, OwnerName, RecipeJson, SnapshotJson, CreatedUtc, ChangedUtc, StoppedUtc, TakenDown, OwnerOnline)
                    VALUES($i,$o,$n,$r,$s,$t,$t,NULL,0,$on)
                    """;
                cmd.Parameters.AddWithValue("$i", id);
                cmd.Parameters.AddWithValue("$o", ownerUserId);
                cmd.Parameters.AddWithValue("$n", ownerName);
                cmd.Parameters.AddWithValue("$r", recipeJson);
                cmd.Parameters.AddWithValue("$s", snapshotJson);
                cmd.Parameters.AddWithValue("$t", t);
                cmd.Parameters.AddWithValue("$on", ownerOnline ? 1 : 0);
                cmd.ExecuteNonQuery();
            }
            AddLogLine(c, tx, id, t, startLine);
            tx.Commit();
        }

        /// <summary>Replaces a live share's snapshot. False when the share is not live (so nothing is written).</summary>
        public bool UpdateSnapshot(string id, string snapshotJson, DateTimeOffset now, string? line)
        {
            long t = now.ToUnixTimeMilliseconds();
            using var c = Open();
            using var tx = c.BeginTransaction();
            using (var cmd = c.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = $"UPDATE RelayShares SET SnapshotJson=$s, ChangedUtc=$t WHERE Id=$i AND {Live}";
                cmd.Parameters.AddWithValue("$s", snapshotJson);
                cmd.Parameters.AddWithValue("$t", t);
                cmd.Parameters.AddWithValue("$i", id);
                if (cmd.ExecuteNonQuery() != 1) return false;
            }
            if (line != null) AddLogLine(c, tx, id, t, line);
            tx.Commit();
            return true;
        }

        /// <summary>Notes a change that has no new snapshot (an update): the time, and the log line if any.</summary>
        public bool Touch(string id, DateTimeOffset now, string? line)
        {
            long t = now.ToUnixTimeMilliseconds();
            using var c = Open();
            using var tx = c.BeginTransaction();
            using (var cmd = c.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = $"UPDATE RelayShares SET ChangedUtc=$t WHERE Id=$i AND {Live}";
                cmd.Parameters.AddWithValue("$t", t);
                cmd.Parameters.AddWithValue("$i", id);
                if (cmd.ExecuteNonQuery() != 1) return false;
            }
            if (line != null) AddLogLine(c, tx, id, t, line);
            tx.Commit();
            return true;
        }

        private static void AddLogLine(SqliteConnection c, SqliteTransaction tx, string id, long atMs, string line)
        {
            using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO RelayShareChanges(ShareId, Seq, AtUtc, Line)
                VALUES($i, COALESCE((SELECT MAX(Seq) FROM RelayShareChanges WHERE ShareId=$i), 0) + 1, $t, $l);
                DELETE FROM RelayShareChanges WHERE ShareId=$i
                    AND Seq <= (SELECT MAX(Seq) FROM RelayShareChanges WHERE ShareId=$i) - $keep;
                """;
            cmd.Parameters.AddWithValue("$i", id);
            cmd.Parameters.AddWithValue("$t", atMs);
            cmd.Parameters.AddWithValue("$l", line);
            cmd.Parameters.AddWithValue("$keep", AccessibleTrader.Sharing.Contracts.RelayShareLimits.LogLinesKept);
            cmd.ExecuteNonQuery();
        }

        /// <summary>
        /// Ends a live share for good. False when it was not live. Its chart and update log are cleared
        /// either way, as the website clears a shared chart it stops (nothing reads a stopped share, so
        /// keeping them would only keep someone's chart on the server). A taken-down share is marked so.
        /// </summary>
        public bool End(string id, DateTimeOffset now, bool takenDown)
        {
            using var c = Open();
            return End(c, null, id, now, takenDown);
        }

        public static bool End(SqliteConnection c, SqliteTransaction? tx, string id, DateTimeOffset now, bool takenDown)
        {
            using var cmd = c.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = takenDown
                ? $"UPDATE RelayShares SET StoppedUtc=$t, TakenDown=1, SnapshotJson='{{}}', RecipeJson='{{}}' WHERE Id=$i AND {Live}"
                : $"UPDATE RelayShares SET StoppedUtc=$t, SnapshotJson='{{}}', RecipeJson='{{}}' WHERE Id=$i AND {Live}";
            cmd.Parameters.AddWithValue("$t", now.ToUnixTimeMilliseconds());
            cmd.Parameters.AddWithValue("$i", id);
            bool was = cmd.ExecuteNonQuery() == 1;
            if (was)
            {
                using var log = c.CreateCommand();
                log.Transaction = tx;
                log.CommandText = "DELETE FROM RelayShareChanges WHERE ShareId=$i";
                log.Parameters.AddWithValue("$i", id);
                log.ExecuteNonQuery();
            }
            if (!was && takenDown)
            {
                // Already stopped: a takedown still marks it, so the record says it was hidden by the site.
                using var mark = c.CreateCommand();
                mark.Transaction = tx;
                mark.CommandText = "UPDATE RelayShares SET TakenDown=1, SnapshotJson='{}', RecipeJson='{}' WHERE Id=$i";
                mark.Parameters.AddWithValue("$i", id);
                mark.ExecuteNonQuery();
            }
            return was;
        }

        /// <summary>Deletes every share of a user (live or not) and its log; returns the ids that were live.</summary>
        public static IReadOnlyList<string> DeleteSharesOf(SqliteConnection c, SqliteTransaction tx, string userId)
        {
            var live = new List<string>();
            using (var sel = c.CreateCommand())
            {
                sel.Transaction = tx;
                sel.CommandText = $"SELECT Id FROM RelayShares WHERE OwnerUserId=$u AND {Live}";
                sel.Parameters.AddWithValue("$u", userId);
                using var r = sel.ExecuteReader();
                while (r.Read()) live.Add(r.GetString(0));
            }
            using var del = c.CreateCommand();
            del.Transaction = tx;
            del.CommandText = """
                DELETE FROM RelayShareChanges WHERE ShareId IN (SELECT Id FROM RelayShares WHERE OwnerUserId=$u);
                DELETE FROM RelayShares WHERE OwnerUserId=$u;
                UPDATE RelayRevokedUsers SET SharesDeleted=1 WHERE UserId=$u;
                """;
            del.Parameters.AddWithValue("$u", userId);
            del.ExecuteNonQuery();
            return live;
        }

        /// <summary>Startup: clears the shares of users whose deletion notice came before the shares could be cleared.</summary>
        public IReadOnlyList<string> ClearSharesOfRevokedUsers()
        {
            var ids = new List<string>();
            foreach (var user in RevokedUsersAwaitingShareDeletion())
            {
                using var c = Open();
                using var tx = c.BeginTransaction();
                ids.AddRange(DeleteSharesOf(c, tx, user));
                tx.Commit();
            }
            return ids;
        }

        /// <summary>Marks every live share of a user online or offline; returns the ids whose state changed.</summary>
        public IReadOnlyList<string> SetOnline(string ownerUserId, bool online)
        {
            using var c = Open();
            using var tx = c.BeginTransaction();
            var ids = new List<string>();
            using (var sel = c.CreateCommand())
            {
                sel.Transaction = tx;
                sel.CommandText = $"SELECT Id FROM RelayShares WHERE OwnerUserId=$o AND {Live} AND OwnerOnline<>$v";
                sel.Parameters.AddWithValue("$o", ownerUserId);
                sel.Parameters.AddWithValue("$v", online ? 1 : 0);
                using var r = sel.ExecuteReader();
                while (r.Read()) ids.Add(r.GetString(0));
            }
            using (var upd = c.CreateCommand())
            {
                upd.Transaction = tx;
                upd.CommandText = $"UPDATE RelayShares SET OwnerOnline=$v WHERE OwnerUserId=$o AND {Live}";
                upd.Parameters.AddWithValue("$o", ownerUserId);
                upd.Parameters.AddWithValue("$v", online ? 1 : 0);
                upd.ExecuteNonQuery();
            }
            tx.Commit();
            return ids;
        }

        private static List<ShareRow> ReadRows(SqliteCommand cmd)
        {
            var list = new List<ShareRow>();
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new ShareRow(r.GetString(0), r.GetString(1), r.GetString(2), r.GetInt64(3), r.GetInt64(4), r.GetInt64(5) != 0));
            return list;
        }
    }
}
