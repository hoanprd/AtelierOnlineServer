using System.Text.Json;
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
    int Eye = 2,
    string Label = "",
    string CreatedAt = "",
    string UpdatedAt = "");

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
        EnsureColumn(conn, "players", "label", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(conn, "players", "updated_at", "TEXT NOT NULL DEFAULT ''");

        using var metaCmd = conn.CreateCommand();
        metaCmd.CommandText = """
            CREATE TABLE IF NOT EXISTS server_meta (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            """;
        metaCmd.ExecuteNonQuery();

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
        r.GetInt32(11),
        r.IsDBNull(12) ? string.Empty : r.GetString(12),
        r.IsDBNull(13) ? string.Empty : r.GetString(13),
        r.IsDBNull(14) ? string.Empty : r.GetString(14));

    private const string SelectCols =
        "id, code, guid, name, gender, session_id, session_count, hair, hair_color, skin, face, eye, label, created_at, updated_at";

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
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    DELETE FROM player_tutorials;
                    DELETE FROM players;
                    DELETE FROM server_meta WHERE key = 'active_player_id';
                    DELETE FROM sqlite_sequence WHERE name = 'players';
                    """;
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }

    public long GetActivePlayerId()
    {
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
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
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            if (playerId > 0)
            {
                using var chk = conn.CreateCommand();
                chk.CommandText = "SELECT COUNT(*) FROM players WHERE id = $id;";
                chk.Parameters.AddWithValue("$id", playerId);
                var exists = Convert.ToInt64(chk.ExecuteScalar() ?? 0L) > 0;
                if (!exists)
                    throw new InvalidOperationException($"Không tìm thấy tài khoản ID={playerId}.");
            }

            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO server_meta (key, value)
                VALUES ('active_player_id', $val)
                ON CONFLICT(key) DO UPDATE SET value = excluded.value;
                """;
            cmd.Parameters.AddWithValue("$val", playerId > 0 ? playerId.ToString() : "0");
            cmd.ExecuteNonQuery();
        }
    }

    public PlayerAccount CreateAccount(string? label, string? name = null, bool setActive = true)
    {
        lock (_lock)
        {
            var safeLabel = string.IsNullOrWhiteSpace(label) ? "Tài khoản mới" : label.Trim();
            var safeName = name?.Trim() ?? string.Empty;
            var guid = $"ao-acc-{Guid.NewGuid():N}";
            var code = $"AO{Random.Shared.Next(100000, 999999)}";
            long id;

            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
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

            if (setActive)
            {
                using var meta = conn.CreateCommand();
                meta.Transaction = tx;
                meta.CommandText = """
                    INSERT INTO server_meta (key, value)
                    VALUES ('active_player_id', $val)
                    ON CONFLICT(key) DO UPDATE SET value = excluded.value;
                    """;
                meta.Parameters.AddWithValue("$val", id.ToString());
                meta.ExecuteNonQuery();
            }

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
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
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
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();

            int deleted;
            using (var delTuto = conn.CreateCommand())
            {
                delTuto.Transaction = tx;
                delTuto.CommandText = "DELETE FROM player_tutorials WHERE player_id = $id;";
                delTuto.Parameters.AddWithValue("$id", playerId);
                delTuto.ExecuteNonQuery();
            }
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
                        var scalar = nextCmd.ExecuteScalar();
                        if (scalar is long lid) nextId = lid;
                    }
                    using var setMeta = conn.CreateCommand();
                    setMeta.Transaction = tx;
                    setMeta.CommandText = """
                        INSERT INTO server_meta (key, value)
                        VALUES ('active_player_id', $val)
                        ON CONFLICT(key) DO UPDATE SET value = excluded.value;
                        """;
                    setMeta.Parameters.AddWithValue("$val", nextId.ToString());
                    setMeta.ExecuteNonQuery();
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
            var activeId = GetActivePlayerId();
            var list = new List<PlayerAccountSummary>();
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT p.id, p.label, p.code, p.guid, p.name, p.gender, p.state_json, p.created_at, p.updated_at,
                       (SELECT COUNT(*) FROM player_tutorials t WHERE t.player_id = p.id AND t.finished <> 0) AS tuto_cnt
                FROM players p
                ORDER BY p.id ASC;
                """;
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var id = r.GetInt64(0);
                var label = r.IsDBNull(1) ? string.Empty : r.GetString(1);
                var code = r.GetString(2);
                var guid = r.GetString(3);
                var name = r.GetString(4);
                var gender = r.GetInt32(5);
                var stateJson = r.IsDBNull(6) ? string.Empty : r.GetString(6);
                var createdAt = r.IsDBNull(7) ? string.Empty : r.GetString(7);
                var updatedAt = r.IsDBNull(8) ? string.Empty : r.GetString(8);
                var tutoCnt = r.GetInt32(9);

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

    private static (int Level, int MainChapter, int QuestCount) ParseStatePreview(string stateJson)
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
                var hero = mmb[0];
                if (hero.TryGetProperty("LV", out var lvEl) && lvEl.TryGetInt32(out var lvVal))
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
        catch { }
        return (lv, chapter, questCnt);
    }

    public AoAccountSavePackage? ExportAccountSave(long playerId)
    {
        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();

            PlayerAccount? acc = null;
            string stateJson = string.Empty;
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = $"SELECT {SelectCols}, state_json FROM players WHERE id = $id LIMIT 1;";
                cmd.Parameters.AddWithValue("$id", playerId);
                using var r = cmd.ExecuteReader();
                if (r.Read())
                {
                    acc = ReadAccount(r);
                    stateJson = r.IsDBNull(15) ? string.Empty : r.GetString(15);
                }
            }
            if (acc is null) return null;

            var tutos = new List<int>();
            using (var tCmd = conn.CreateCommand())
            {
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

            var profile = new AoAccountProfileSnapshot
            {
                Code = acc.Code,
                Guid = acc.Guid,
                Name = acc.Name,
                Gender = acc.Gender,
                Hair = acc.Hair,
                HairColor = acc.HairColor,
                Skin = acc.Skin,
                Face = acc.Face,
                Eye = acc.Eye
            };

            var pkg = new AoAccountSavePackage
            {
                Format = AoAccountSavePackage.CurrentFormat,
                SchemaVersion = AoAccountSavePackage.CurrentSchemaVersion,
                ExportedUtc = DateTime.UtcNow.ToString("O"),
                ServerVersion = "3.15.3",
                Label = string.IsNullOrWhiteSpace(acc.Label) ? acc.Name : acc.Label,
                Account = profile,
                CompletedTutorialDfs = tutos,
                State = stateEl
            };
            pkg.Sha256 = AoAccountSavePackage.ComputeHash(pkg.Format, pkg.SchemaVersion, profile, tutos, stateEl);
            return pkg;
        }
    }

    public PlayerAccount ImportAccountSave(AoAccountSavePackage pkg, bool setActive = true, long overwritePlayerId = 0)
    {
        if (pkg is null) throw new InvalidOperationException("Dữ liệu save rỗng.");
        if (!string.Equals(pkg.Format, AoAccountSavePackage.CurrentFormat, StringComparison.Ordinal))
            throw new InvalidOperationException($"Sai định dạng file save: '{pkg.Format}' (cần '{AoAccountSavePackage.CurrentFormat}').");
        if (pkg.SchemaVersion != AoAccountSavePackage.CurrentSchemaVersion)
            throw new InvalidOperationException($"Phiên bản schema không tương thích: {pkg.SchemaVersion}.");

        var profile = pkg.Account ?? new AoAccountProfileSnapshot();
        var tutos = (pkg.CompletedTutorialDfs ?? []).Distinct().OrderBy(x => x).ToList();
        var rawStateJson = pkg.State.HasValue && pkg.State.Value.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined
            ? pkg.State.Value.GetRawText()
            : string.Empty;

        if (!string.IsNullOrWhiteSpace(pkg.Sha256))
        {
            var expected = AoAccountSavePackage.ComputeHash(pkg.Format, pkg.SchemaVersion, profile, tutos, pkg.State);
            if (!string.Equals(pkg.Sha256.Trim(), expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("File save bị hỏng hoặc đã bị chỉnh sửa (SHA-256 không khớp).");
        }

        lock (_lock)
        {
            using var conn = new SqliteConnection(_connectionString);
            conn.Open();
            using var tx = conn.BeginTransaction();

            long targetId;
            var safeLabel = string.IsNullOrWhiteSpace(pkg.Label)
                ? (string.IsNullOrWhiteSpace(profile.Name) ? "Imported Save" : profile.Name)
                : pkg.Label.Trim();
            var safeCode = string.IsNullOrWhiteSpace(profile.Code) ? $"AO{Random.Shared.Next(100000, 999999)}" : profile.Code.Trim();

            if (overwritePlayerId > 0)
            {
                using var chk = conn.CreateCommand();
                chk.Transaction = tx;
                chk.CommandText = "SELECT COUNT(*) FROM players WHERE id = $id;";
                chk.Parameters.AddWithValue("$id", overwritePlayerId);
                if (Convert.ToInt64(chk.ExecuteScalar() ?? 0L) <= 0)
                    throw new InvalidOperationException($"Không tìm thấy tài khoản ID={overwritePlayerId} để ghi đè.");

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

            if (setActive)
            {
                using var meta = conn.CreateCommand();
                meta.Transaction = tx;
                meta.CommandText = """
                    INSERT INTO server_meta (key, value)
                    VALUES ('active_player_id', $val)
                    ON CONFLICT(key) DO UPDATE SET value = excluded.value;
                    """;
                meta.Parameters.AddWithValue("$val", targetId.ToString());
                meta.ExecuteNonQuery();
            }

            tx.Commit();

            using var sel = conn.CreateCommand();
            sel.CommandText = $"SELECT {SelectCols} FROM players WHERE id = $id LIMIT 1;";
            sel.Parameters.AddWithValue("$id", targetId);
            using var r = sel.ExecuteReader();
            if (r.Read()) return ReadAccount(r);
            throw new InvalidOperationException("Import xong nhưng không đọc lại được tài khoản.");
        }
    }
}
