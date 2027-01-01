using System.Text.Json;
using AOOfflineServer.Core.Diagnostics;
using Microsoft.Data.Sqlite;

namespace AOOfflineServer.Core.Storage;

/// <summary>
/// Thread-safe, WAL-enabled SQLite repository with schema versioning (PRAGMA user_version),
/// busy_timeout=5000, foreign_keys=ON, online-safe backups, and multi-account save import/export.
/// Shared by both AOOfflineServer and AOOfflineServer.Launcher.
/// </summary>
public sealed class PlayerDatabase : IPlayerRepository
{
    public const int CurrentSchemaVersion = 1;
    public const string CurrentDbFileName = "ao_offline.db";
    public const string LegacyDbFileName = "ao_private.db";

    private const string SelectCols =
        "id, code, guid, name, gender, session_id, session_count, hair, hair_color, skin, face, eye, label, created_at, updated_at";

    private readonly string _connectionString;
    private readonly bool _readOnly;
    private readonly object _lock = new();

    public string DbPath { get; }

    public PlayerDatabase(string dbPath, bool readOnly = false)
    {
        DbPath = Path.GetFullPath(dbPath);
        _readOnly = readOnly;
        if (!_readOnly)
        {
            var dir = Path.GetDirectoryName(DbPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DbPath,
            Mode = readOnly ? SqliteOpenMode.ReadOnly : SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 5,
            Pooling = !readOnly
        }.ToString();

        if (!_readOnly)
        {
            Initialize();
        }
    }

    private SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA busy_timeout = 5000; PRAGMA foreign_keys = ON;";
        pragma.ExecuteNonQuery();
        return conn;
    }

    private void Initialize()
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using (var wal = conn.CreateCommand())
            {
                wal.CommandText = "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;";
                wal.ExecuteNonQuery();
            }

            var ver = ReadUserVersion(conn);
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = """
                    CREATE TABLE IF NOT EXISTS players (
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        code TEXT NOT NULL,
                        guid TEXT NOT NULL UNIQUE,
                        name TEXT NOT NULL,
                        gender INTEGER NOT NULL DEFAULT 0,
                        session_id INTEGER NOT NULL DEFAULT 1001,
                        session_count INTEGER NOT NULL DEFAULT 1,
                        hair INTEGER NOT NULL DEFAULT 1,
                        hair_color INTEGER NOT NULL DEFAULT 1,
                        skin INTEGER NOT NULL DEFAULT 1,
                        face INTEGER NOT NULL DEFAULT 1,
                        eye INTEGER NOT NULL DEFAULT 2,
                        created_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP
                    );
                    """;
                cmd.ExecuteNonQuery();
            }

            EnsureColumn(conn, "players", "hair", "INTEGER NOT NULL DEFAULT 1");
            EnsureColumn(conn, "players", "hair_color", "INTEGER NOT NULL DEFAULT 1");
            EnsureColumn(conn, "players", "skin", "INTEGER NOT NULL DEFAULT 1");
            EnsureColumn(conn, "players", "face", "INTEGER NOT NULL DEFAULT 1");
            EnsureColumn(conn, "players", "eye", "INTEGER NOT NULL DEFAULT 2");
            EnsureColumn(conn, "players", "state_json", "TEXT NOT NULL DEFAULT ''");
            EnsureColumn(conn, "players", "label", "TEXT NOT NULL DEFAULT ''");
            EnsureColumn(conn, "players", "updated_at", "TEXT NOT NULL DEFAULT ''");

            using (var metaCmd = conn.CreateCommand())
            {
                metaCmd.CommandText = """
                    CREATE TABLE IF NOT EXISTS server_meta (
                        key TEXT PRIMARY KEY,
                        value TEXT NOT NULL
                    );
                    """;
                metaCmd.ExecuteNonQuery();
            }

            using (var tutoCmd = conn.CreateCommand())
            {
                tutoCmd.CommandText = """
                    CREATE TABLE IF NOT EXISTS player_tutorials (
                        player_id INTEGER NOT NULL,
                        tutorial_df INTEGER NOT NULL,
                        finished INTEGER NOT NULL DEFAULT 1,
                        updated_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
                        PRIMARY KEY (player_id, tutorial_df),
                        FOREIGN KEY (player_id) REFERENCES players(id) ON DELETE CASCADE
                    );
                    """;
                tutoCmd.ExecuteNonQuery();
            }

            using (var mailCmd = conn.CreateCommand())
            {
                mailCmd.CommandText = """
                    CREATE TABLE IF NOT EXISTS gm_mail_log (
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        batch_id TEXT NOT NULL,
                        player_id INTEGER NOT NULL,
                        title TEXT NOT NULL,
                        message TEXT NOT NULL,
                        expire_at_jst TEXT NOT NULL,
                        attachments_json TEXT NOT NULL,
                        present_ids_json TEXT NOT NULL,
                        sent_at_jst TEXT NOT NULL,
                        withdrawn_at_jst TEXT NOT NULL DEFAULT '',
                        FOREIGN KEY (player_id) REFERENCES players(id) ON DELETE CASCADE
                    );
                    CREATE INDEX IF NOT EXISTS idx_gm_mail_log_batch ON gm_mail_log(batch_id);
                    CREATE INDEX IF NOT EXISTS idx_gm_mail_log_player ON gm_mail_log(player_id, id DESC);
                    """;
                mailCmd.ExecuteNonQuery();
            }

            if (ver < CurrentSchemaVersion)
            {
                using var setVer = conn.CreateCommand();
                setVer.CommandText = $"PRAGMA user_version = {CurrentSchemaVersion};";
                setVer.ExecuteNonQuery();
            }
        }
    }

    private static int ReadUserVersion(SqliteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(cmd.ExecuteScalar() ?? 0);
    }

    public int GetSchemaVersion()
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            return ReadUserVersion(conn);
        }
    }

    public string GetJournalMode()
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "PRAGMA journal_mode;";
            return (cmd.ExecuteScalar() as string ?? string.Empty).ToLowerInvariant();
        }
    }

    public static bool TableExists(SqliteConnection conn, string tableName)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=$name;";
        cmd.Parameters.AddWithValue("$name", tableName);
        return Convert.ToInt64(cmd.ExecuteScalar() ?? 0L) > 0;
    }

    public static bool ColumnExists(SqliteConnection conn, string tableName, string colName)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info({tableName});";
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            if (string.Equals(r.GetString(1), colName, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static void EnsureColumn(SqliteConnection conn, string table, string col, string defSql)
    {
        if (ColumnExists(conn, table, col)) return;
        using var alter = conn.CreateCommand();
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {col} {defSql};";
        alter.ExecuteNonQuery();
    }

    private static void SetActiveMetaTx(SqliteConnection conn, SqliteTransaction tx, long playerId)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO server_meta (key, value)
            VALUES ('active_player_id', $val)
            ON CONFLICT(key) DO UPDATE SET value = excluded.value;
            """;
        cmd.Parameters.AddWithValue("$val", playerId > 0 ? playerId.ToString() : "0");
        cmd.ExecuteNonQuery();
    }

    private static PlayerAccount ReadAccount(SqliteDataReader r) => new(
        r.GetInt64(0),
        r.GetString(1),
        r.GetString(2),
        r.GetString(3),
        r.GetInt32(4),
        r.GetInt32(5),
        r.GetInt32(6),
        r.GetInt32(7),
        r.GetInt32(8),
        r.GetInt32(9),
        r.GetInt32(10),
        r.GetInt32(11),
        r.IsDBNull(12) ? string.Empty : r.GetString(12),
        r.IsDBNull(13) ? string.Empty : r.GetString(13),
        r.IsDBNull(14) ? string.Empty : r.GetString(14));

    public PlayerAccount GetOrCreateByGuid(string? guid, string? name = null, int gender = 0)
    {
        lock (_lock)
        {
            var safeGuid = string.IsNullOrWhiteSpace(guid) ? "local-mumu-default-guid" : guid.Trim();
            using var conn = OpenConnection();

            using (var sel = conn.CreateCommand())
            {
                sel.CommandText = $"SELECT {SelectCols} FROM players WHERE guid = $guid LIMIT 1;";
                sel.Parameters.AddWithValue("$guid", safeGuid);
                using var r = sel.ExecuteReader();
                if (r.Read()) return ReadAccount(r);
            }

            var safeName = name?.Trim() ?? string.Empty;
            var code = $"AO{Random.Shared.Next(100000, 999999)}";
            using (var ins = conn.CreateCommand())
            {
                ins.CommandText = """
                    INSERT INTO players (code, guid, name, gender, session_id, session_count)
                    VALUES ($code, $guid, $name, $gender, 1001, 1);
                    SELECT last_insert_rowid();
                    """;
                ins.Parameters.AddWithValue("$code", code);
                ins.Parameters.AddWithValue("$guid", safeGuid);
                ins.Parameters.AddWithValue("$name", safeName);
                ins.Parameters.AddWithValue("$gender", gender);
                var id = (long)(ins.ExecuteScalar() ?? 1L);
                return new PlayerAccount(id, code, safeGuid, safeName, gender, 1001, 1);
            }
        }
    }

    public PlayerAccount? GetById(long id)
    {
        if (id <= 0) return null;
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT {SelectCols} FROM players WHERE id = $id LIMIT 1;";
            cmd.Parameters.AddWithValue("$id", id);
            using var r = cmd.ExecuteReader();
            return r.Read() ? ReadAccount(r) : null;
        }
    }

    public PlayerAccount? GetByIdOrFirst(long id)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            if (id > 0)
            {
                using var exact = conn.CreateCommand();
                exact.CommandText = $"SELECT {SelectCols} FROM players WHERE id = $id LIMIT 1;";
                exact.Parameters.AddWithValue("$id", id);
                using var er = exact.ExecuteReader();
                if (er.Read()) return ReadAccount(er);
            }

            using var first = conn.CreateCommand();
            first.CommandText = $"SELECT {SelectCols} FROM players ORDER BY id ASC LIMIT 1;";
            using var r = first.ExecuteReader();
            return r.Read() ? ReadAccount(r) : null;
        }
    }

    public PlayerAccount UpdateAppearance(long playerId, string? name, int gender, int hair, int hairColor, int skin, int face, int eye)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using (var upd = conn.CreateCommand())
            {
                upd.CommandText = """
                    UPDATE players
                    SET name = CASE WHEN $name <> '' THEN $name ELSE name END,
                        gender = $gender,
                        hair = $hair,
                        hair_color = $hairColor,
                        skin = $skin,
                        face = $face,
                        eye = $eye,
                        updated_at = CURRENT_TIMESTAMP
                    WHERE id = $id;
                    """;
                upd.Parameters.AddWithValue("$id", playerId);
                upd.Parameters.AddWithValue("$name", string.IsNullOrWhiteSpace(name) ? string.Empty : name.Trim());
                upd.Parameters.AddWithValue("$gender", gender);
                upd.Parameters.AddWithValue("$hair", hair);
                upd.Parameters.AddWithValue("$hairColor", hairColor);
                upd.Parameters.AddWithValue("$skin", skin);
                upd.Parameters.AddWithValue("$face", face);
                upd.Parameters.AddWithValue("$eye", eye);
                upd.ExecuteNonQuery();
            }

            using var sel = conn.CreateCommand();
            sel.CommandText = $"SELECT {SelectCols} FROM players WHERE id = $id LIMIT 1;";
            sel.Parameters.AddWithValue("$id", playerId);
            using var r = sel.ExecuteReader();
            if (r.Read()) return ReadAccount(r);
            return GetOrCreateByGuid(null);
        }
    }

    public (int SessionId, int SessionCount) BumpSession(long playerId)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var upd = conn.CreateCommand();
            upd.CommandText = """
                UPDATE players SET session_count = session_count + 1 WHERE id = $id;
                SELECT session_id, session_count FROM players WHERE id = $id LIMIT 1;
                """;
                upd.Parameters.AddWithValue("$id", playerId);
            using var r = upd.ExecuteReader();
            return r.Read() ? (r.GetInt32(0), r.GetInt32(1)) : ((int)playerId, 1);
        }
    }

    public List<int> GetCompletedTutorialDfs(long playerId)
    {
        lock (_lock)
        {
            var result = new List<int>();
            using var conn = OpenConnection();
            if (!TableExists(conn, "player_tutorials")) return result;
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT tutorial_df FROM player_tutorials WHERE player_id = $pid AND finished <> 0 ORDER BY tutorial_df ASC;";
            cmd.Parameters.AddWithValue("$pid", playerId);
            using var r = cmd.ExecuteReader();
            while (r.Read()) result.Add(r.GetInt32(0));
            return result;
        }
    }

    public void MarkTutorialFinished(long playerId, int tutorialDf)
    {
        if (tutorialDf <= 0) return;
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO player_tutorials (player_id, tutorial_df, finished, updated_at)
                VALUES ($pid, $df, 1, CURRENT_TIMESTAMP)
                ON CONFLICT(player_id, tutorial_df) DO UPDATE SET finished = 1, updated_at = CURRENT_TIMESTAMP;
                """;
            cmd.Parameters.AddWithValue("$pid", playerId);
            cmd.Parameters.AddWithValue("$df", tutorialDf);
            cmd.ExecuteNonQuery();
        }
    }

    public string GetStateJson(long playerId)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT state_json FROM players WHERE id = $id;";
            cmd.Parameters.AddWithValue("$id", playerId);
            return cmd.ExecuteScalar() as string ?? string.Empty;
        }
    }

    public void SaveStateJson(long playerId, string json)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE players SET state_json = $json, updated_at = CURRENT_TIMESTAMP WHERE id = $id;";
            cmd.Parameters.AddWithValue("$json", json ?? string.Empty);
            cmd.Parameters.AddWithValue("$id", playerId);
            cmd.ExecuteNonQuery();
        }
    }

    public void ResetPlayer(long playerId)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();
            using (var del = conn.CreateCommand())
            {
                del.Transaction = tx;
                del.CommandText = "DELETE FROM player_tutorials WHERE player_id = $id;";
                del.Parameters.AddWithValue("$id", playerId);
                del.ExecuteNonQuery();
            }
            using (var upd = conn.CreateCommand())
            {
                upd.Transaction = tx;
                upd.CommandText = """
                    UPDATE players
                    SET name = 'テスト', gender = 0, hair = 1, hair_color = 1, skin = 1, face = 1, eye = 2,
                        state_json = '', session_id = 1, session_count = 1, updated_at = CURRENT_TIMESTAMP
                    WHERE id = $id;
                    """;
                upd.Parameters.AddWithValue("$id", playerId);
                upd.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }

    public void ResetAllPlayers()
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                DELETE FROM player_tutorials;
                DELETE FROM players;
                DELETE FROM server_meta WHERE key = 'active_player_id';
                DELETE FROM sqlite_sequence WHERE name = 'players';
                """;
            cmd.ExecuteNonQuery();
            tx.Commit();
        }
    }

    public long GetActivePlayerId()
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            if (!TableExists(conn, "server_meta")) return 0;
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT value FROM server_meta WHERE key = 'active_player_id' LIMIT 1;";
            var raw = cmd.ExecuteScalar() as string;
            return long.TryParse(raw, out var id) && id > 0 ? id : 0;
        }
    }

    public void SetActivePlayerId(long playerId)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            if (playerId > 0)
            {
                using var chk = conn.CreateCommand();
                chk.CommandText = "SELECT COUNT(*) FROM players WHERE id = $id;";
                chk.Parameters.AddWithValue("$id", playerId);
                if (Convert.ToInt64(chk.ExecuteScalar() ?? 0L) <= 0)
                    throw new InvalidOperationException($"Account ID={playerId} not found.");
            }

            using var tx = conn.BeginTransaction();
            SetActiveMetaTx(conn, tx, playerId);
            tx.Commit();
        }
    }

    public PlayerAccount CreateAccount(string? label, string? name = null, bool setActive = true)
    {
        lock (_lock)
        {
            var safeLabel = string.IsNullOrWhiteSpace(label) ? "New Account" : label.Trim();
            var safeName = name?.Trim() ?? string.Empty;
            var guid = $"ao-acc-{Guid.NewGuid():N}";
            var code = $"AO{Random.Shared.Next(100000, 999999)}";
            long id;

            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();
            using (var ins = conn.CreateCommand())
            {
                ins.Transaction = tx;
                ins.CommandText = """
                    INSERT INTO players (code, guid, name, gender, session_id, session_count, label, state_json, updated_at)
                    VALUES ($code, $guid, $name, 0, 1001, 1, $label, '', CURRENT_TIMESTAMP);
                    SELECT last_insert_rowid();
                    """;
                ins.Parameters.AddWithValue("$code", code);
                ins.Parameters.AddWithValue("$guid", guid);
                ins.Parameters.AddWithValue("$name", safeName);
                ins.Parameters.AddWithValue("$label", safeLabel);
                id = (long)(ins.ExecuteScalar() ?? 1L);
            }

            if (setActive) SetActiveMetaTx(conn, tx, id);
            tx.Commit();

            using var sel = conn.CreateCommand();
            sel.CommandText = $"SELECT {SelectCols} FROM players WHERE id = $id LIMIT 1;";
            sel.Parameters.AddWithValue("$id", id);
            using var r = sel.ExecuteReader();
            return r.Read() ? ReadAccount(r) : new PlayerAccount(id, code, guid, safeName, 0, 1001, 1, Label: safeLabel);
        }
    }

    public bool RenameAccountLabel(long playerId, string label)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE players SET label = $label, updated_at = CURRENT_TIMESTAMP WHERE id = $id;";
            cmd.Parameters.AddWithValue("$id", playerId);
            cmd.Parameters.AddWithValue("$label", label.Trim());
            return cmd.ExecuteNonQuery() > 0;
        }
    }

    public bool DeleteAccount(long playerId)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();

            if (TableExists(conn, "player_tutorials"))
            {
                using var delTuto = conn.CreateCommand();
                delTuto.Transaction = tx;
                delTuto.CommandText = "DELETE FROM player_tutorials WHERE player_id = $id;";
                delTuto.Parameters.AddWithValue("$id", playerId);
                delTuto.ExecuteNonQuery();
            }

            int deleted;
            using (var delPlayer = conn.CreateCommand())
            {
                delPlayer.Transaction = tx;
                delPlayer.CommandText = "DELETE FROM players WHERE id = $id;";
                delPlayer.Parameters.AddWithValue("$id", playerId);
                deleted = delPlayer.ExecuteNonQuery();
            }

            if (deleted > 0)
            {
                long currentActive = 0;
                using (var getMeta = conn.CreateCommand())
                {
                    getMeta.Transaction = tx;
                    getMeta.CommandText = "SELECT value FROM server_meta WHERE key = 'active_player_id' LIMIT 1;";
                    long.TryParse(getMeta.ExecuteScalar() as string, out currentActive);
                }
                if (currentActive == playerId)
                {
                    long nextId = 0;
                    using (var nextCmd = conn.CreateCommand())
                    {
                        nextCmd.Transaction = tx;
                        nextCmd.CommandText = "SELECT id FROM players ORDER BY id ASC LIMIT 1;";
                        if (nextCmd.ExecuteScalar() is long lid) nextId = lid;
                    }
                    SetActiveMetaTx(conn, tx, nextId);
                }
            }

            tx.Commit();
            return deleted > 0;
        }
    }

    public List<PlayerAccountSummary> ListAccounts()
    {
        lock (_lock)
        {
            if (!File.Exists(DbPath)) return [];
            using var conn = OpenConnection();
            if (!TableExists(conn, "players")) return [];

            long activeId = 0;
            if (TableExists(conn, "server_meta"))
            {
                using var meta = conn.CreateCommand();
                meta.CommandText = "SELECT value FROM server_meta WHERE key = 'active_player_id' LIMIT 1;";
                long.TryParse(meta.ExecuteScalar() as string, out activeId);
            }

            var hasLabel = ColumnExists(conn, "players", "label");
            var hasUpdated = ColumnExists(conn, "players", "updated_at");
            var hasState = ColumnExists(conn, "players", "state_json");
            var hasTuto = TableExists(conn, "player_tutorials");

            var labelExpr = hasLabel ? "p.label" : "''";
            var updatedExpr = hasUpdated ? "p.updated_at" : "p.created_at";
            var stateExpr = hasState ? "p.state_json" : "''";
            var tutoExpr = hasTuto
                ? "(SELECT COUNT(*) FROM player_tutorials t WHERE t.player_id = p.id AND t.finished <> 0)"
                : "0";

            var list = new List<PlayerAccountSummary>();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                SELECT p.id, {labelExpr}, p.code, p.guid, p.name, p.gender, {stateExpr}, p.created_at, {updatedExpr}, {tutoExpr}
                FROM players p
                ORDER BY p.id ASC;
                """;
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var id = r.GetInt64(0);
                var label = r.IsDBNull(1) ? string.Empty : r.GetString(1);
                var code = r.IsDBNull(2) ? string.Empty : r.GetString(2);
                var guid = r.IsDBNull(3) ? string.Empty : r.GetString(3);
                var name = r.IsDBNull(4) ? string.Empty : r.GetString(4);
                var gender = r.IsDBNull(5) ? 0 : r.GetInt32(5);
                var stateJson = r.IsDBNull(6) ? string.Empty : r.GetString(6);
                var createdAt = r.IsDBNull(7) ? string.Empty : r.GetString(7);
                var updatedAt = r.IsDBNull(8) ? string.Empty : r.GetString(8);
                var tutoCnt = r.IsDBNull(9) ? 0 : r.GetInt32(9);

                var (lv, chapter, questCnt) = ParseStatePreview(stateJson);
                list.Add(new PlayerAccountSummary(
                    id,
                    string.IsNullOrWhiteSpace(label) ? (string.IsNullOrWhiteSpace(name) ? $"Account #{id}" : name) : label,
                    code,
                    guid,
                    name,
                    gender,
                    lv,
                    chapter,
                    tutoCnt,
                    questCnt,
                    id == activeId,
                    createdAt,
                    updatedAt));
            }
            return list;
        }
    }

    public static (int Level, int MainChapter, int QuestCount) ParseStatePreview(string stateJson)
    {
        if (string.IsNullOrWhiteSpace(stateJson)) return (1, 0, 0);
        int lv = 1, chapter = 0, questCnt = 0;
        try
        {
            using var doc = JsonDocument.Parse(stateJson);
            var root = doc.RootElement;
            if (root.TryGetProperty("Party", out var p)
                && p.TryGetProperty("MMB", out var mmb)
                && mmb.ValueKind == JsonValueKind.Array
                && mmb.GetArrayLength() > 0)
            {
                if (mmb[0].TryGetProperty("LV", out var lvEl) && lvEl.TryGetInt32(out var lvVal))
                    lv = lvVal;
            }
            if (root.TryGetProperty("Quests", out var q) && q.ValueKind == JsonValueKind.Array)
                questCnt = q.GetArrayLength();
            if (root.TryGetProperty("ClearedQuestDfs", out var cq) && cq.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in cq.EnumerateArray())
                {
                    if (!el.TryGetInt32(out var df)) continue;
                    if (df >= 100001000 && df < 100099000)
                    {
                        var ch = (df - 100000000) / 1000;
                        if (ch > chapter) chapter = ch;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            AoDiag.Warn("DB", "Failed parsing state_json preview", ex);
        }
        return (lv, chapter, questCnt);
    }

    public AoAccountSavePackage? ExportAccountSave(long playerId)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            var hasLabel = ColumnExists(conn, "players", "label");
            var hasState = ColumnExists(conn, "players", "state_json");
            var labelExpr = hasLabel ? "label" : "''";
            var stateExpr = hasState ? "state_json" : "''";

            AoAccountProfileSnapshot? profile = null;
            string label = string.Empty;
            string stateJson = string.Empty;
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $"SELECT code, guid, name, gender, hair, hair_color, skin, face, eye, {labelExpr}, {stateExpr} FROM players WHERE id = $id LIMIT 1;";
                cmd.Parameters.AddWithValue("$id", playerId);
                using var r = cmd.ExecuteReader();
                if (r.Read())
                {
                    profile = new AoAccountProfileSnapshot
                    {
                        Code = r.IsDBNull(0) ? string.Empty : r.GetString(0),
                        Guid = r.IsDBNull(1) ? string.Empty : r.GetString(1),
                        Name = r.IsDBNull(2) ? string.Empty : r.GetString(2),
                        Gender = r.IsDBNull(3) ? 0 : r.GetInt32(3),
                        Hair = r.IsDBNull(4) ? 1 : r.GetInt32(4),
                        HairColor = r.IsDBNull(5) ? 1 : r.GetInt32(5),
                        Skin = r.IsDBNull(6) ? 1 : r.GetInt32(6),
                        Face = r.IsDBNull(7) ? 1 : r.GetInt32(7),
                        Eye = r.IsDBNull(8) ? 2 : r.GetInt32(8)
                    };
                    label = r.IsDBNull(9) ? string.Empty : r.GetString(9);
                    stateJson = r.IsDBNull(10) ? string.Empty : r.GetString(10);
                }
            }
            if (profile is null) return null;

            var tutos = new List<int>();
            if (TableExists(conn, "player_tutorials"))
            {
                using var tCmd = conn.CreateCommand();
                tCmd.CommandText = "SELECT tutorial_df FROM player_tutorials WHERE player_id = $pid AND finished <> 0 ORDER BY tutorial_df ASC;";
                tCmd.Parameters.AddWithValue("$pid", playerId);
                using var tr = tCmd.ExecuteReader();
                while (tr.Read()) tutos.Add(tr.GetInt32(0));
            }

            JsonElement? stateEl = null;
            if (!string.IsNullOrWhiteSpace(stateJson))
            {
                using var doc = JsonDocument.Parse(stateJson);
                stateEl = doc.RootElement.Clone();
            }

            var pkg = new AoAccountSavePackage
            {
                Format = AoAccountSavePackage.CurrentFormat,
                SchemaVersion = AoAccountSavePackage.CurrentSchemaVersion,
                ExportedUtc = DateTime.UtcNow.ToString("O"),
                ServerVersion = "3.15.3",
                Label = string.IsNullOrWhiteSpace(label) ? profile.Name : label,
                Account = profile,
                CompletedTutorialDfs = tutos,
                State = stateEl
            };
            pkg.Sha256 = AoAccountSavePackage.ComputeHash(pkg.Format, pkg.SchemaVersion, profile, tutos, stateEl);
            return pkg;
        }
    }

    public PlayerAccount ImportAccountSave(
        AoAccountSavePackage pkg,
        bool setActive = true,
        long overwritePlayerId = 0,
        string? overrideLabel = null)
    {
        AoAccountSavePackage.Validate(pkg);

        var profile = pkg.Account ?? new AoAccountProfileSnapshot();
        var tutos = (pkg.CompletedTutorialDfs ?? []).Distinct().OrderBy(x => x).ToList();
        var rawStateJson = pkg.State.HasValue && pkg.State.Value.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined
            ? pkg.State.Value.GetRawText()
            : string.Empty;

        lock (_lock)
        {
            using var conn = OpenConnection();
            using var tx = conn.BeginTransaction();

            long targetId;
            var safeLabel = !string.IsNullOrWhiteSpace(overrideLabel)
                ? overrideLabel.Trim()
                : (string.IsNullOrWhiteSpace(pkg.Label)
                    ? (string.IsNullOrWhiteSpace(profile.Name) ? "Imported Save" : profile.Name)
                    : pkg.Label.Trim());
            var safeCode = string.IsNullOrWhiteSpace(profile.Code) ? $"AO{Random.Shared.Next(100000, 999999)}" : profile.Code.Trim();

            if (overwritePlayerId > 0)
            {
                using var chk = conn.CreateCommand();
                chk.Transaction = tx;
                chk.CommandText = "SELECT COUNT(*) FROM players WHERE id = $id;";
                chk.Parameters.AddWithValue("$id", overwritePlayerId);
                if (Convert.ToInt64(chk.ExecuteScalar() ?? 0L) <= 0)
                    throw new InvalidOperationException($"Account ID={overwritePlayerId} not found for overwrite.");

                using (var upd = conn.CreateCommand())
                {
                    upd.Transaction = tx;
                    upd.CommandText = """
                        UPDATE players
                        SET code = $code, name = $name, gender = $gender,
                            hair = $hair, hair_color = $hairColor, skin = $skin, face = $face, eye = $eye,
                            label = $label, state_json = $state, updated_at = CURRENT_TIMESTAMP
                        WHERE id = $id;
                        """;
                    upd.Parameters.AddWithValue("$id", overwritePlayerId);
                    upd.Parameters.AddWithValue("$code", safeCode);
                    upd.Parameters.AddWithValue("$name", profile.Name ?? string.Empty);
                    upd.Parameters.AddWithValue("$gender", profile.Gender);
                    upd.Parameters.AddWithValue("$hair", profile.Hair);
                    upd.Parameters.AddWithValue("$hairColor", profile.HairColor);
                    upd.Parameters.AddWithValue("$skin", profile.Skin);
                    upd.Parameters.AddWithValue("$face", profile.Face);
                    upd.Parameters.AddWithValue("$eye", profile.Eye);
                    upd.Parameters.AddWithValue("$label", safeLabel);
                    upd.Parameters.AddWithValue("$state", rawStateJson);
                    upd.ExecuteNonQuery();
                }

                using (var delTuto = conn.CreateCommand())
                {
                    delTuto.Transaction = tx;
                    delTuto.CommandText = "DELETE FROM player_tutorials WHERE player_id = $pid;";
                    delTuto.Parameters.AddWithValue("$pid", overwritePlayerId);
                    delTuto.ExecuteNonQuery();
                }

                targetId = overwritePlayerId;
            }
            else
            {
                var safeGuid = string.IsNullOrWhiteSpace(profile.Guid) ? $"ao-acc-{Guid.NewGuid():N}" : profile.Guid.Trim();
                using (var dup = conn.CreateCommand())
                {
                    dup.Transaction = tx;
                    dup.CommandText = "SELECT COUNT(*) FROM players WHERE guid = $guid;";
                    dup.Parameters.AddWithValue("$guid", safeGuid);
                    if (Convert.ToInt64(dup.ExecuteScalar() ?? 0L) > 0)
                        safeGuid = $"ao-imp-{Guid.NewGuid():N}";
                }

                using var ins = conn.CreateCommand();
                ins.Transaction = tx;
                ins.CommandText = """
                    INSERT INTO players (code, guid, name, gender, session_id, session_count, hair, hair_color, skin, face, eye, label, state_json, updated_at)
                    VALUES ($code, $guid, $name, $gender, 1001, 1, $hair, $hairColor, $skin, $face, $eye, $label, $state, CURRENT_TIMESTAMP);
                    SELECT last_insert_rowid();
                    """;
                ins.Parameters.AddWithValue("$code", safeCode);
                ins.Parameters.AddWithValue("$guid", safeGuid);
                ins.Parameters.AddWithValue("$name", profile.Name ?? string.Empty);
                ins.Parameters.AddWithValue("$gender", profile.Gender);
                ins.Parameters.AddWithValue("$hair", profile.Hair);
                ins.Parameters.AddWithValue("$hairColor", profile.HairColor);
                ins.Parameters.AddWithValue("$skin", profile.Skin);
                ins.Parameters.AddWithValue("$face", profile.Face);
                ins.Parameters.AddWithValue("$eye", profile.Eye);
                ins.Parameters.AddWithValue("$label", safeLabel);
                ins.Parameters.AddWithValue("$state", rawStateJson);
                targetId = (long)(ins.ExecuteScalar() ?? 1L);
            }

            foreach (var df in tutos)
            {
                using var insT = conn.CreateCommand();
                insT.Transaction = tx;
                insT.CommandText = """
                    INSERT INTO player_tutorials (player_id, tutorial_df, finished, updated_at)
                    VALUES ($pid, $df, 1, CURRENT_TIMESTAMP)
                    ON CONFLICT(player_id, tutorial_df) DO UPDATE SET finished = 1, updated_at = CURRENT_TIMESTAMP;
                    """;
                insT.Parameters.AddWithValue("$pid", targetId);
                insT.Parameters.AddWithValue("$df", df);
                insT.ExecuteNonQuery();
            }

            if (setActive) SetActiveMetaTx(conn, tx, targetId);
            tx.Commit();

            using var sel = conn.CreateCommand();
            sel.CommandText = $"SELECT {SelectCols} FROM players WHERE id = $id LIMIT 1;";
            sel.Parameters.AddWithValue("$id", targetId);
            using var r = sel.ExecuteReader();
            if (r.Read()) return ReadAccount(r);
            throw new InvalidOperationException("Import succeeded, but failed to reload the account.");
        }
    }

    public long InsertGmMailLog(
        string batchId,
        long playerId,
        string title,
        string message,
        string expireAtJst,
        string attachmentsJson,
        string presentIdsJson,
        string sentAtJst)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO gm_mail_log (batch_id, player_id, title, message, expire_at_jst, attachments_json, present_ids_json, sent_at_jst, withdrawn_at_jst)
                VALUES ($batch, $pid, $ttl, $msg, $exp, $att, $pids, $sent, '');
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("$batch", batchId);
            cmd.Parameters.AddWithValue("$pid", playerId);
            cmd.Parameters.AddWithValue("$ttl", title);
            cmd.Parameters.AddWithValue("$msg", message);
            cmd.Parameters.AddWithValue("$exp", expireAtJst);
            cmd.Parameters.AddWithValue("$att", attachmentsJson);
            cmd.Parameters.AddWithValue("$pids", presentIdsJson);
            cmd.Parameters.AddWithValue("$sent", sentAtJst);
            return Convert.ToInt64(cmd.ExecuteScalar() ?? 0L);
        }
    }

    public List<GmMailLogEntry> ListGmMailLogs(long playerId = 0, int limit = 100)
    {
        var safeLimit = Math.Clamp(limit, 1, 500);
        lock (_lock)
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            if (playerId > 0)
            {
                cmd.CommandText = """
                    SELECT id, batch_id, player_id, title, message, expire_at_jst, attachments_json, present_ids_json, sent_at_jst, withdrawn_at_jst
                    FROM gm_mail_log
                    WHERE player_id = $pid
                    ORDER BY id DESC
                    LIMIT $lim;
                    """;
                cmd.Parameters.AddWithValue("$pid", playerId);
            }
            else
            {
                cmd.CommandText = """
                    SELECT id, batch_id, player_id, title, message, expire_at_jst, attachments_json, present_ids_json, sent_at_jst, withdrawn_at_jst
                    FROM gm_mail_log
                    ORDER BY id DESC
                    LIMIT $lim;
                    """;
            }
            cmd.Parameters.AddWithValue("$lim", safeLimit);

            var list = new List<GmMailLogEntry>();
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new GmMailLogEntry(
                    r.GetInt64(0),
                    r.GetString(1),
                    r.GetInt64(2),
                    r.GetString(3),
                    r.GetString(4),
                    r.GetString(5),
                    r.GetString(6),
                    r.GetString(7),
                    r.GetString(8),
                    r.IsDBNull(9) ? string.Empty : r.GetString(9)));
            }
            return list;
        }
    }

    public int MarkGmMailWithdrawn(string? batchId, long playerId, long presentId, string withdrawnAtJst)
    {
        lock (_lock)
        {
            using var conn = OpenConnection();
            if (!string.IsNullOrWhiteSpace(batchId))
            {
                using var cmd = conn.CreateCommand();
                cmd.CommandText = """
                    UPDATE gm_mail_log
                    SET withdrawn_at_jst = $ts
                    WHERE batch_id = $batch AND withdrawn_at_jst = '';
                    """;
                cmd.Parameters.AddWithValue("$ts", withdrawnAtJst);
                cmd.Parameters.AddWithValue("$batch", batchId.Trim());
                return cmd.ExecuteNonQuery();
            }

            if (playerId <= 0 || presentId <= 0) return 0;

            var matchedIds = new List<long>();
            using (var sel = conn.CreateCommand())
            {
                sel.CommandText = """
                    SELECT id, present_ids_json
                    FROM gm_mail_log
                    WHERE player_id = $pid AND withdrawn_at_jst = '';
                    """;
                sel.Parameters.AddWithValue("$pid", playerId);
                using var r = sel.ExecuteReader();
                while (r.Read())
                {
                    var logId = r.GetInt64(0);
                    var raw = r.GetString(1);
                    try
                    {
                        var pids = JsonSerializer.Deserialize<List<long>>(raw);
                        if (pids is not null && pids.Contains(presentId))
                        {
                            matchedIds.Add(logId);
                        }
                    }
                    catch (Exception ex)
                    {
                        AoDiag.Warn("DB", $"Invalid present_ids_json in gm_mail_log #{logId}", ex);
                    }
                }
            }

            var updated = 0;
            foreach (var logId in matchedIds)
            {
                using var upd = conn.CreateCommand();
                upd.CommandText = "UPDATE gm_mail_log SET withdrawn_at_jst = $ts WHERE id = $id;";
                upd.Parameters.AddWithValue("$ts", withdrawnAtJst);
                upd.Parameters.AddWithValue("$id", logId);
                updated += upd.ExecuteNonQuery();
            }
            return updated;
        }
    }

    public long GetDatabaseFileSizeBytes()
    {
        try
        {
            long total = File.Exists(DbPath) ? new FileInfo(DbPath).Length : 0;
            var wal = DbPath + "-wal";
            if (File.Exists(wal)) total += new FileInfo(wal).Length;
            return total;
        }
        catch (Exception ex)
        {
            AoDiag.Warn("DB", "Failed to read database file size", ex);
            return 0;
        }
    }

    public void BackupToFile(string destPath)
    {
        lock (_lock)
        {
            var destDir = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(destDir)) Directory.CreateDirectory(destDir);
            var dstStr = new SqliteConnectionStringBuilder { DataSource = destPath, Pooling = false }.ToString();
            using var src = OpenConnection();
            using var dst = new SqliteConnection(dstStr);
            dst.Open();
            src.BackupDatabase(dst);
        }
    }

    public void CheckpointAndClosePool()
    {
        lock (_lock)
        {
            if (!_readOnly && File.Exists(DbPath))
            {
                try
                {
                    using var conn = OpenConnection();
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "PRAGMA wal_checkpoint(TRUNCATE);";
                    cmd.ExecuteNonQuery();
                    SqliteConnection.ClearPool(conn);
                }
                catch (Exception ex)
                {
                    AoDiag.Warn("DB", "WAL checkpoint failed on close", ex);
                }
            }
            SqliteConnection.ClearAllPools();
        }
    }

    public void Dispose()
    {
        CheckpointAndClosePool();
    }
}
