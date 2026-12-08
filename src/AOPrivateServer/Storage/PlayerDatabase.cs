using Microsoft.Data.Sqlite;

namespace AOPrivateServer.Storage;

public sealed record PlayerAccount(
    long Id,
    string Code,
    string Guid,
    string Name,
    int Gender,
    int SessionId,
    int SessionCount,
    int Hair = 1,
    int HairColor = 1,
    int Skin = 1,
    int Face = 1,
    int Eye = 2);

public sealed class PlayerDatabase
{
    private readonly string _connectionString;
    private readonly object _lock = new();

    public PlayerDatabase(string dbPath)
    {
        var dir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        _connectionString = $"Data Source={dbPath}";
        Initialize();
    }

    private void Initialize()
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var cmd = conn.CreateCommand();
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

        // Safely migrate existing PoC databases that lack appearance columns
        EnsureColumn(conn, "players", "hair", "INTEGER NOT NULL DEFAULT 1");
        EnsureColumn(conn, "players", "hair_color", "INTEGER NOT NULL DEFAULT 1");
        EnsureColumn(conn, "players", "skin", "INTEGER NOT NULL DEFAULT 1");
        EnsureColumn(conn, "players", "face", "INTEGER NOT NULL DEFAULT 1");
        EnsureColumn(conn, "players", "eye", "INTEGER NOT NULL DEFAULT 2");
        EnsureColumn(conn, "players", "state_json", "TEXT NOT NULL DEFAULT ''");

        using var tutoCmd = conn.CreateCommand();
        tutoCmd.CommandText = """
            CREATE TABLE IF NOT EXISTS player_tutorials (
                player_id INTEGER NOT NULL,
                tutorial_df INTEGER NOT NULL,
                finished INTEGER NOT NULL DEFAULT 1,
                updated_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
                PRIMARY KEY (player_id, tutorial_df)
            );
            """;
        tutoCmd.ExecuteNonQuery();
    }

    private static void EnsureColumn(SqliteConnection conn, string table, string col, string defSql)
    {
        using var info = conn.CreateCommand();
        info.CommandText = $"PRAGMA table_info({table});";
        using var r = info.ExecuteReader();
        while (r.Read())
        {
            if (string.Equals(r.GetString(1), col, StringComparison.OrdinalIgnoreCase))
                return;
        }
        r.Close();
        using var alter = conn.CreateCommand();
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {col} {defSql};";
        alter.ExecuteNonQuery();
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
        r.GetInt32(11));

    private const string SelectCols =
        "id, code, guid, name, gender, session_id, session_count, hair, hair_color, skin, face, eye";

    public PlayerAccount GetOrCreateByGuid(string? guid, string? name = null, int gender = 0)
    {
        lock (_lock)
        {
            var safeGuid = string.IsNullOrWhiteSpace(guid) ? "local-mumu-default-guid" : guid.Trim();
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            using (var sel = conn.CreateCommand())
            {
                sel.CommandText = $"SELECT {SelectCols} FROM players WHERE guid = $guid LIMIT 1;";
                sel.Parameters.AddWithValue("$guid", safeGuid);
                using var r = sel.ExecuteReader();
                if (r.Read())
                {
                    return ReadAccount(r);
                }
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
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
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
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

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
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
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
                        eye = $eye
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
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var upd = conn.CreateCommand();
            upd.CommandText = """
                UPDATE players SET session_count = session_count + 1 WHERE id = $id;
                SELECT session_id, session_count FROM players WHERE id = $id LIMIT 1;
                """;
            upd.Parameters.AddWithValue("$id", playerId);
            using var r = upd.ExecuteReader();
            if (r.Read())
            {
                return (r.GetInt32(0), r.GetInt32(1));
            }
            return ((int)playerId, 1);
        }
    }

    public List<int> GetCompletedTutorialDfs(long playerId)
    {
        lock (_lock)
        {
            var result = new List<int>();
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT tutorial_df FROM player_tutorials WHERE player_id = $pid AND finished <> 0 ORDER BY tutorial_df ASC;";
            cmd.Parameters.AddWithValue("$pid", playerId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                result.Add(r.GetInt32(0));
            }
            return result;
        }
    }

    public void MarkTutorialFinished(long playerId, int tutorialDf)
    {
        if (tutorialDf <= 0) return;
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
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
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT state_json FROM players WHERE id = $id;";
            cmd.Parameters.AddWithValue("$id", playerId);
            var res = cmd.ExecuteScalar();
            return res is string s ? s : string.Empty;
        }
    }

    public void SaveStateJson(long playerId, string json)
    {
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE players SET state_json = $json WHERE id = $id;";
            cmd.Parameters.AddWithValue("$json", json ?? string.Empty);
            cmd.Parameters.AddWithValue("$id", playerId);
            cmd.ExecuteNonQuery();
        }
    }

    public void ResetPlayer(long playerId)
    {
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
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
                        state_json = '', session_id = 1, session_count = 1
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
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    DELETE FROM player_tutorials;
                    DELETE FROM players;
                    DELETE FROM sqlite_sequence WHERE name = 'players';
                    """;
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }
}
