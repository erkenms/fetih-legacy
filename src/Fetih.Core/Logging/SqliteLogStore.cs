namespace Fetih.Core.Logging;

using Microsoft.Data.Sqlite;

public sealed record LogRow(
    long Ts,
    string Server,
    string Level,
    string Event,
    string Message,
    uint? AccountId,
    uint? CharacterId,
    string DataJson,
    string Exception);

public sealed record ActivityRow(
    uint CharacterId,
    long BucketUtc,
    uint MapId,
    int Kills,
    int Attacks,
    int Jumps,
    int Chats,
    long SilverGained,
    int ItemsLooted);

// Single SQLite (WAL) store for structured logs and 5-minute player activity buckets.
public static class SqliteLogStore
{
    public static string CurrentPath { get; private set; }

    public static SqliteConnection Open(string path, bool readOnly = false)
    {
        if (!readOnly)
        {
            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
        }

        var csb = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 5,
        };
        var conn = new SqliteConnection(csb.ToString());
        conn.Open();

        using var pragma = conn.CreateCommand();
        pragma.CommandText = readOnly
            ? "PRAGMA busy_timeout = 5000;"
            : "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL; PRAGMA busy_timeout = 5000;";
        pragma.ExecuteNonQuery();
        return conn;
    }

    public static void Initialize(string path)
    {
        CurrentPath = path;
        using var conn = Open(path);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            CREATE TABLE IF NOT EXISTS logs (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                ts INTEGER NOT NULL,
                server TEXT NOT NULL,
                level TEXT NOT NULL,
                event TEXT,
                msg TEXT NOT NULL,
                account_id INTEGER,
                character_id INTEGER,
                data_json TEXT,
                exc TEXT
            );
            CREATE INDEX IF NOT EXISTS idx_logs_ts ON logs(ts);
            CREATE INDEX IF NOT EXISTS idx_logs_server_level ON logs(server, level, ts);
            CREATE INDEX IF NOT EXISTS idx_logs_event ON logs(event, ts);
            CREATE INDEX IF NOT EXISTS idx_logs_char ON logs(character_id, ts);
            CREATE INDEX IF NOT EXISTS idx_logs_acc ON logs(account_id, ts);

            CREATE TABLE IF NOT EXISTS activity_5m (
                character_id INTEGER NOT NULL,
                bucket_utc INTEGER NOT NULL,
                map_id INTEGER NOT NULL,
                kills INTEGER NOT NULL DEFAULT 0,
                attacks INTEGER NOT NULL DEFAULT 0,
                jumps INTEGER NOT NULL DEFAULT 0,
                chats INTEGER NOT NULL DEFAULT 0,
                silver_gained INTEGER NOT NULL DEFAULT 0,
                items_looted INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (character_id, bucket_utc)
            );
            CREATE INDEX IF NOT EXISTS idx_activity_bucket ON activity_5m(bucket_utc);
            """;
        cmd.ExecuteNonQuery();
    }

    public static void InsertLogs(string path, IReadOnlyList<LogRow> rows)
    {
        if (rows.Count == 0)
            return;
        using var conn = Open(path);
        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO logs (ts, server, level, event, msg, account_id, character_id, data_json, exc)
            VALUES ($ts, $server, $level, $event, $msg, $acc, $char, $data, $exc)
            """;
        var pTs = cmd.Parameters.Add("$ts", SqliteType.Integer);
        var pServer = cmd.Parameters.Add("$server", SqliteType.Text);
        var pLevel = cmd.Parameters.Add("$level", SqliteType.Text);
        var pEvent = cmd.Parameters.Add("$event", SqliteType.Text);
        var pMsg = cmd.Parameters.Add("$msg", SqliteType.Text);
        var pAcc = cmd.Parameters.Add("$acc", SqliteType.Integer);
        var pChar = cmd.Parameters.Add("$char", SqliteType.Integer);
        var pData = cmd.Parameters.Add("$data", SqliteType.Text);
        var pExc = cmd.Parameters.Add("$exc", SqliteType.Text);
        cmd.Prepare();

        foreach (var r in rows)
        {
            pTs.Value = r.Ts;
            pServer.Value = r.Server;
            pLevel.Value = r.Level;
            pEvent.Value = (object)r.Event ?? DBNull.Value;
            pMsg.Value = r.Message;
            pAcc.Value = r.AccountId.HasValue ? (long)r.AccountId.Value : DBNull.Value;
            pChar.Value = r.CharacterId.HasValue ? (long)r.CharacterId.Value : DBNull.Value;
            pData.Value = (object)r.DataJson ?? DBNull.Value;
            pExc.Value = (object)r.Exception ?? DBNull.Value;
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public static void UpsertActivity(string path, IReadOnlyList<ActivityRow> rows)
    {
        if (rows.Count == 0)
            return;
        using var conn = Open(path);
        using var tx = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO activity_5m (character_id, bucket_utc, map_id, kills, attacks, jumps, chats, silver_gained, items_looted)
            VALUES ($c, $b, $m, $k, $a, $j, $ch, $s, $i)
            ON CONFLICT(character_id, bucket_utc) DO UPDATE SET
                map_id = excluded.map_id,
                kills = kills + excluded.kills,
                attacks = attacks + excluded.attacks,
                jumps = jumps + excluded.jumps,
                chats = chats + excluded.chats,
                silver_gained = silver_gained + excluded.silver_gained,
                items_looted = items_looted + excluded.items_looted
            """;
        var pC = cmd.Parameters.Add("$c", SqliteType.Integer);
        var pB = cmd.Parameters.Add("$b", SqliteType.Integer);
        var pM = cmd.Parameters.Add("$m", SqliteType.Integer);
        var pK = cmd.Parameters.Add("$k", SqliteType.Integer);
        var pA = cmd.Parameters.Add("$a", SqliteType.Integer);
        var pJ = cmd.Parameters.Add("$j", SqliteType.Integer);
        var pCh = cmd.Parameters.Add("$ch", SqliteType.Integer);
        var pS = cmd.Parameters.Add("$s", SqliteType.Integer);
        var pI = cmd.Parameters.Add("$i", SqliteType.Integer);
        cmd.Prepare();

        foreach (var r in rows)
        {
            pC.Value = (long)r.CharacterId;
            pB.Value = r.BucketUtc;
            pM.Value = (long)r.MapId;
            pK.Value = r.Kills;
            pA.Value = r.Attacks;
            pJ.Value = r.Jumps;
            pCh.Value = r.Chats;
            pS.Value = r.SilverGained;
            pI.Value = r.ItemsLooted;
            cmd.ExecuteNonQuery();
        }
        tx.Commit();
    }

    public static void Prune(string path, int retainDays)
    {
        if (retainDays <= 0)
            return;
        long cutoff = DateTimeOffset.UtcNow.AddDays(-retainDays).ToUnixTimeSeconds();
        using var conn = Open(path);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM logs WHERE ts < $c; DELETE FROM activity_5m WHERE bucket_utc < $c;";
        cmd.Parameters.AddWithValue("$c", cutoff);
        cmd.ExecuteNonQuery();
    }
}
