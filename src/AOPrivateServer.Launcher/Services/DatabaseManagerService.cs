using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace AOPrivateServer.Launcher.Services;

public sealed record LauncherAccountInfo(
    long Id,
    string Label,
    string Code,
    string Guid,
    string Name,
    int Gender,
    int Level,
    int MainChapter,
    int TutorialCount,
    int QuestCount,
    bool IsActive,
    string CreatedAt,
    string UpdatedAt)
{
    public string DisplayName
    {
        get
        {
            var tag = IsActive ? "★ " : "";
            var shownLabel = string.IsNullOrWhiteSpace(Label)
                ? (string.IsNullOrWhiteSpace(Name) ? $"Acc #{Id}" : Name)
                : Label;
            var stage = Gender == 0 ? Loc.T("LNC_ACC_STAGE_NEW", "Chưa tạo NV") : $"Lv.{Level} | Ch.{MainChapter}";
            return $"{tag}[#{Id}] {shownLabel} ({stage})";
        }
    }
}

public sealed class LauncherSavePackage
{
    public const string CurrentFormat = "AOOfflineServer.AccountSave";
    public const string LegacyFormat = "AOPrivateServer.AccountSave";
    public const int CurrentSchemaVersion = 1;

    public static bool IsSupportedFormat(string? format) =>
        string.Equals(format, CurrentFormat, StringComparison.Ordinal)
        || string.Equals(format, LegacyFormat, StringComparison.Ordinal);

    public string Format { get; set; } = CurrentFormat;
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public string ExportedUtc { get; set; } = string.Empty;
    public string ServerVersion { get; set; } = "3.15.3";
    public string Label { get; set; } = string.Empty;
    public LauncherSaveProfile Account { get; set; } = new();
    public List<int> CompletedTutorialDfs { get; set; } = [];
    public JsonElement? State { get; set; }
    public string Sha256 { get; set; } = string.Empty;

    public static string CanonicalizeState(JsonElement? state)
    {
        if (!state.HasValue || state.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return string.Empty;
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions
        {
            Indented = false,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }))
        {
            WriteCanonical(w, state.Value);
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static void WriteCanonical(Utf8JsonWriter writer, JsonElement el)
    {
        switch (el.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var prop in el.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(prop.Name);
                    WriteCanonical(writer, prop.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in el.EnumerateArray())
                    WriteCanonical(writer, item);
                writer.WriteEndArray();
                break;
            default:
                el.WriteTo(writer);
                break;
        }
    }

    public static string ComputeHash(
        string format,
        int schemaVersion,
        LauncherSaveProfile account,
        IReadOnlyList<int> completedTutorialDfs,
        JsonElement? state)
    {
        var sorted = completedTutorialDfs.OrderBy(x => x);
        var canonicalState = CanonicalizeState(state);
        var canonical = $"{format}|{schemaVersion}|{account.Code}|{account.Name}|{account.Gender}|{string.Join(",", sorted)}|{canonicalState}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }
}

public sealed class LauncherSaveProfile
{
    public string Code { get; set; } = string.Empty;
    public string Guid { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Gender { get; set; }
    public int Hair { get; set; } = 1;
    public int HairColor { get; set; } = 1;
    public int Skin { get; set; } = 1;
    public int Face { get; set; } = 1;
    public int Eye { get; set; } = 2;
}

public sealed record DatabaseSummary(
    bool Exists,
    long FileSizeBytes,
    DateTime? LastModified,
    int PlayerCount,
    string PlayerSummary,
    int TutorialFlagCount,
    int ActiveQuestCount);

/// <summary>
/// Manages multi-account SQLite save databases, .ao-save.json v1 export/import (with SHA-256 verification),
/// legacy .db save import, backups, restores, and live sync against running AOPrivateServer /admin/accounts/*.
/// </summary>
public sealed class DatabaseManagerService
{
    private static readonly JsonSerializerOptions PrettyJson = new() { WriteIndented = true };
    private static readonly JsonSerializerOptions CaseInsensitiveJson = new() { PropertyNameCaseInsensitive = true };
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(5) };

    public void EnsureSchema(string dbPath)
    {
        var dir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var connStr = new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString();
        using var conn = new SqliteConnection(connStr);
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
            CREATE TABLE IF NOT EXISTS player_tutorials (
                player_id INTEGER NOT NULL,
                tutorial_df INTEGER NOT NULL,
                finished INTEGER NOT NULL DEFAULT 1,
                updated_at TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP,
                PRIMARY KEY (player_id, tutorial_df)
            );
            CREATE TABLE IF NOT EXISTS server_meta (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            """;
        cmd.ExecuteNonQuery();

        EnsureColumn(conn, "players", "hair", "INTEGER NOT NULL DEFAULT 1");
        EnsureColumn(conn, "players", "hair_color", "INTEGER NOT NULL DEFAULT 1");
        EnsureColumn(conn, "players", "skin", "INTEGER NOT NULL DEFAULT 1");
        EnsureColumn(conn, "players", "face", "INTEGER NOT NULL DEFAULT 1");
        EnsureColumn(conn, "players", "eye", "INTEGER NOT NULL DEFAULT 2");
        EnsureColumn(conn, "players", "state_json", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(conn, "players", "label", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(conn, "players", "updated_at", "TEXT NOT NULL DEFAULT ''");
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

    public (long ActiveId, List<LauncherAccountInfo> Accounts) ListAccounts(string dbPath)
    {
        if (!File.Exists(dbPath)) return (0, []);
        try
        {
            var connStr = new SqliteConnectionStringBuilder { DataSource = dbPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString();
            using var conn = new SqliteConnection(connStr);
            conn.Open();

            if (!TableExists(conn, "players")) return (0, []);

            long activeId = 0;
            if (TableExists(conn, "server_meta"))
            {
                using var meta = conn.CreateCommand();
                meta.CommandText = "SELECT value FROM server_meta WHERE key = 'active_player_id' LIMIT 1;";
                long.TryParse(meta.ExecuteScalar() as string, out activeId);
            }

            bool hasLabel = ColumnExists(conn, "players", "label");
            bool hasUpdated = ColumnExists(conn, "players", "updated_at");
            bool hasState = ColumnExists(conn, "players", "state_json");
            bool hasTuto = TableExists(conn, "player_tutorials");

            var labelExpr = hasLabel ? "p.label" : "''";
            var updatedExpr = hasUpdated ? "p.updated_at" : "p.created_at";
            var stateExpr = hasState ? "p.state_json" : "''";
            var tutoExpr = hasTuto ? "(SELECT COUNT(*) FROM player_tutorials t WHERE t.player_id = p.id AND t.finished <> 0)" : "0";

            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                SELECT p.id, {labelExpr}, p.code, p.guid, p.name, p.gender, {stateExpr}, p.created_at, {updatedExpr}, {tutoExpr}
                FROM players p
                ORDER BY p.id ASC;
                """;
            var list = new List<LauncherAccountInfo>();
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
                var effectiveLabel = string.IsNullOrWhiteSpace(label) ? (string.IsNullOrWhiteSpace(name) ? $"Account #{id}" : name) : label;
                list.Add(new LauncherAccountInfo(id, effectiveLabel, code, guid, name, gender, lv, chapter, tutoCnt, questCnt, id == activeId, createdAt, updatedAt));
            }

            if (activeId == 0 && list.Count == 1)
            {
                // Display single legacy DB account clearly without mutating DB unexpectedly
                activeId = list[0].Id;
            }

            return (activeId, list);
        }
        catch
        {
            return (0, []);
        }
    }

    public DatabaseSummary Inspect(string dbPath)
    {
        if (!File.Exists(dbPath))
        {
            return new DatabaseSummary(false, 0, null, 0, Loc.T("LNC_DB_EMPTY_FMT", "Chưa có tài khoản — Hãy tạo mới hoặc Import file save!"), 0, 0);
        }

        var fi = new FileInfo(dbPath);
        var (activeId, accounts) = ListAccounts(dbPath);
        if (accounts.Count == 0)
        {
            return new DatabaseSummary(true, fi.Length, fi.LastWriteTime, 0, Loc.T("LNC_DB_EMPTY_FMT", "DB chưa có tài khoản — Hãy tạo mới hoặc Import save!"), 0, 0);
        }

        var cur = accounts.FirstOrDefault(a => a.Id == activeId) ?? accounts.Last();
        var displayName = string.IsNullOrWhiteSpace(cur.Name) ? Loc.T("LNC_ACC_UNNAMED", "<Chưa đặt tên>") : cur.Name;
        var stage = cur.Gender == 0 ? Loc.T("LNC_ACC_STAGE_NEW_GEN0", "Chưa tạo NV (GEN=0)") : $"Lv.{cur.Level} | Ch.{cur.MainChapter} | GEN={cur.Gender}";
        var summary = Loc.F("LNC_DB_SUMMARY_FMT", "[{0}] {1} ({2}) | {3}\nTutorial: {4} flags | Quests: {5} | Tổng: {6} acc", cur.Label, displayName, cur.Code, stage, cur.TutorialCount, cur.QuestCount, accounts.Count);
        return new DatabaseSummary(true, fi.Length, fi.LastWriteTime, accounts.Count, summary, cur.TutorialCount, cur.QuestCount);
    }

    public LauncherAccountInfo CreateAccount(string dbPath, string label, bool setActive = true)
    {
        EnsureSchema(dbPath);
        var safeLabel = string.IsNullOrWhiteSpace(label) ? Loc.T("LNC_ACC_DEFAULT_NEW", "Tài khoản mới") : label.Trim();
        var guid = $"ao-acc-{Guid.NewGuid():N}";
        var code = $"AO{Random.Shared.Next(100000, 999999)}";
        long newId;

        var connStr = new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString();
        using (var conn = new SqliteConnection(connStr))
        {
            conn.Open();
            using var tx = conn.BeginTransaction();
            using (var ins = conn.CreateCommand())
            {
                ins.Transaction = tx;
                ins.CommandText = """
                    INSERT INTO players (code, guid, name, gender, session_id, session_count, label, state_json, updated_at)
                    VALUES ($code, $guid, '', 0, 1001, 1, $label, '', CURRENT_TIMESTAMP);
                    SELECT last_insert_rowid();
                    """;
                ins.Parameters.AddWithValue("$code", code);
                ins.Parameters.AddWithValue("$guid", guid);
                ins.Parameters.AddWithValue("$label", safeLabel);
                newId = (long)(ins.ExecuteScalar() ?? 1L);
            }
            if (setActive)
                SetActiveMetaTx(conn, tx, newId);
            tx.Commit();
        }

        var (_, accounts) = ListAccounts(dbPath);
        return accounts.First(a => a.Id == newId);
    }

    public void SetActiveAccount(string dbPath, long accountId)
    {
        EnsureSchema(dbPath);
        var connStr = new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString();
        using var conn = new SqliteConnection(connStr);
        conn.Open();
        using var tx = conn.BeginTransaction();
        SetActiveMetaTx(conn, tx, accountId);
        tx.Commit();
    }

    public void RenameAccount(string dbPath, long accountId, string label)
    {
        EnsureSchema(dbPath);
        var connStr = new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString();
        using var conn = new SqliteConnection(connStr);
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE players SET label = $label, updated_at = CURRENT_TIMESTAMP WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", accountId);
        cmd.Parameters.AddWithValue("$label", label.Trim());
        cmd.ExecuteNonQuery();
    }

    public void DeleteAccount(string dbPath, long accountId)
    {
        EnsureSchema(dbPath);
        var connStr = new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString();
        using var conn = new SqliteConnection(connStr);
        conn.Open();
        using var tx = conn.BeginTransaction();

        using (var delT = conn.CreateCommand())
        {
            delT.Transaction = tx;
            delT.CommandText = "DELETE FROM player_tutorials WHERE player_id = $id;";
            delT.Parameters.AddWithValue("$id", accountId);
            delT.ExecuteNonQuery();
        }
        using (var delP = conn.CreateCommand())
        {
            delP.Transaction = tx;
            delP.CommandText = "DELETE FROM players WHERE id = $id;";
            delP.Parameters.AddWithValue("$id", accountId);
            delP.ExecuteNonQuery();
        }

        long nextId = 0;
        using (var sel = conn.CreateCommand())
        {
            sel.Transaction = tx;
            sel.CommandText = "SELECT id FROM players ORDER BY id ASC LIMIT 1;";
            var s = sel.ExecuteScalar();
            if (s is long lid) nextId = lid;
        }
        SetActiveMetaTx(conn, tx, nextId);
        tx.Commit();
    }

    public string? ResetAccount(string dbPath, long accountId, bool backupJsonFirst)
    {
        EnsureSchema(dbPath);
        string? backupPath = null;
        if (backupJsonFirst)
        {
            var dir = GetBackupDir(dbPath);
            Directory.CreateDirectory(dir);
            backupPath = Path.Combine(dir, $"account_{accountId}_{DateTime.Now:yyyyMMdd_HHmmss}_pre_reset.ao-save.json");
            ExportAccountToJson(dbPath, accountId, backupPath);
        }

        var connStr = new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString();
        using var conn = new SqliteConnection(connStr);
        conn.Open();
        using var tx = conn.BeginTransaction();
        using (var delT = conn.CreateCommand())
        {
            delT.Transaction = tx;
            delT.CommandText = "DELETE FROM player_tutorials WHERE player_id = $id;";
            delT.Parameters.AddWithValue("$id", accountId);
            delT.ExecuteNonQuery();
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
            upd.Parameters.AddWithValue("$id", accountId);
            upd.ExecuteNonQuery();
        }
        tx.Commit();
        return backupPath;
    }

    public LauncherSavePackage ExportAccountPackage(string dbPath, long accountId)
    {
        if (!File.Exists(dbPath))
            throw new FileNotFoundException("Không tìm thấy file DB.", dbPath);

        var connStr = new SqliteConnectionStringBuilder { DataSource = dbPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString();
        using var conn = new SqliteConnection(connStr);
        conn.Open();

        bool hasLabel = ColumnExists(conn, "players", "label");
        bool hasState = ColumnExists(conn, "players", "state_json");
        var labelExpr = hasLabel ? "label" : "''";
        var stateExpr = hasState ? "state_json" : "''";

        LauncherSaveProfile? profile = null;
        string label = string.Empty;
        string stateJson = string.Empty;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = $"SELECT code, guid, name, gender, hair, hair_color, skin, face, eye, {labelExpr}, {stateExpr} FROM players WHERE id = $id LIMIT 1;";
            cmd.Parameters.AddWithValue("$id", accountId);
            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                profile = new LauncherSaveProfile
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
        if (profile is null)
            throw new InvalidOperationException($"Không tìm thấy tài khoản ID={accountId}.");

        var tutos = new List<int>();
        if (TableExists(conn, "player_tutorials"))
        {
            using var tCmd = conn.CreateCommand();
            tCmd.CommandText = "SELECT tutorial_df FROM player_tutorials WHERE player_id = $pid AND finished <> 0 ORDER BY tutorial_df ASC;";
            tCmd.Parameters.AddWithValue("$pid", accountId);
            using var tr = tCmd.ExecuteReader();
            while (tr.Read()) tutos.Add(tr.GetInt32(0));
        }

        JsonElement? stateEl = null;
        if (!string.IsNullOrWhiteSpace(stateJson))
        {
            using var doc = JsonDocument.Parse(stateJson);
            stateEl = doc.RootElement.Clone();
        }

        var pkg = new LauncherSavePackage
        {
            Format = LauncherSavePackage.CurrentFormat,
            SchemaVersion = LauncherSavePackage.CurrentSchemaVersion,
            ExportedUtc = DateTime.UtcNow.ToString("O"),
            ServerVersion = "3.15.3",
            Label = string.IsNullOrWhiteSpace(label) ? profile.Name : label,
            Account = profile,
            CompletedTutorialDfs = tutos,
            State = stateEl
        };
        pkg.Sha256 = LauncherSavePackage.ComputeHash(pkg.Format, pkg.SchemaVersion, profile, tutos, stateEl);
        return pkg;
    }

    public void ExportAccountToJson(string dbPath, long accountId, string outJsonPath)
    {
        var pkg = ExportAccountPackage(dbPath, accountId);
        var dir = Path.GetDirectoryName(outJsonPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(outJsonPath, JsonSerializer.Serialize(pkg, PrettyJson), new UTF8Encoding(false));
    }

    public List<LauncherSavePackage> LoadSavePackagesFromFile(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("Không tìm thấy file save.", filePath);

        if (filePath.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
        {
            var (_, list) = ListAccounts(filePath);
            if (list.Count == 0)
                throw new InvalidOperationException("File DB này không chứa tài khoản nào.");
            return list.Select(a => ExportAccountPackage(filePath, a.Id)).ToList();
        }

        var json = File.ReadAllText(filePath, Encoding.UTF8);
        var pkg = JsonSerializer.Deserialize<LauncherSavePackage>(json, CaseInsensitiveJson)
            ?? throw new InvalidOperationException("Không đọc được file JSON save.");
        ValidatePackage(pkg);
        return [pkg];
    }

    public LauncherAccountInfo ImportPackageIntoDb(string dbPath, LauncherSavePackage pkg, string? overrideLabel = null, bool setActive = true)
    {
        ValidatePackage(pkg);
        EnsureSchema(dbPath);

        var profile = pkg.Account;
        var tutos = (pkg.CompletedTutorialDfs ?? []).Distinct().OrderBy(x => x).ToList();
        var rawStateJson = pkg.State.HasValue && pkg.State.Value.ValueKind is not JsonValueKind.Null and not JsonValueKind.Undefined
            ? pkg.State.Value.GetRawText()
            : string.Empty;

        var safeLabel = !string.IsNullOrWhiteSpace(overrideLabel)
            ? overrideLabel.Trim()
            : (string.IsNullOrWhiteSpace(pkg.Label) ? (string.IsNullOrWhiteSpace(profile.Name) ? "Imported Save" : profile.Name) : pkg.Label.Trim());
        var safeCode = string.IsNullOrWhiteSpace(profile.Code) ? $"AO{Random.Shared.Next(100000, 999999)}" : profile.Code.Trim();
        var safeGuid = string.IsNullOrWhiteSpace(profile.Guid) ? $"ao-acc-{Guid.NewGuid():N}" : profile.Guid.Trim();

        long newId;
        var connStr = new SqliteConnectionStringBuilder { DataSource = dbPath, Pooling = false }.ToString();
        using (var conn = new SqliteConnection(connStr))
        {
            conn.Open();
            using var tx = conn.BeginTransaction();

            using (var dup = conn.CreateCommand())
            {
                dup.Transaction = tx;
                dup.CommandText = "SELECT COUNT(*) FROM players WHERE guid = $guid;";
                dup.Parameters.AddWithValue("$guid", safeGuid);
                if (Convert.ToInt64(dup.ExecuteScalar() ?? 0L) > 0)
                    safeGuid = $"ao-imp-{Guid.NewGuid():N}";
            }

            using (var ins = conn.CreateCommand())
            {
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
                newId = (long)(ins.ExecuteScalar() ?? 1L);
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
                insT.Parameters.AddWithValue("$pid", newId);
                insT.Parameters.AddWithValue("$df", df);
                insT.ExecuteNonQuery();
            }

            if (setActive)
                SetActiveMetaTx(conn, tx, newId);

            tx.Commit();
        }

        var (_, list) = ListAccounts(dbPath);
        return list.First(a => a.Id == newId);
    }

    public async Task<bool> TryPostServerAccountAsync(int port, string route, object payload, CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.PostAsJsonAsync($"http://127.0.0.1:{port}{route}", payload, ct).ConfigureAwait(false);
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    private static void ValidatePackage(LauncherSavePackage pkg)
    {
        if (!LauncherSavePackage.IsSupportedFormat(pkg.Format))
            throw new InvalidOperationException($"Sai định dạng file save: '{pkg.Format}' (cần '{LauncherSavePackage.CurrentFormat}').");
        if (pkg.SchemaVersion != LauncherSavePackage.CurrentSchemaVersion)
            throw new InvalidOperationException($"Phiên bản schema không tương thích: {pkg.SchemaVersion}.");
        if (!string.IsNullOrWhiteSpace(pkg.Sha256))
        {
            var expected = LauncherSavePackage.ComputeHash(pkg.Format, pkg.SchemaVersion, pkg.Account, pkg.CompletedTutorialDfs ?? [], pkg.State);
            if (!string.Equals(pkg.Sha256.Trim(), expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("File save bị hỏng hoặc SHA-256 không khớp!");
        }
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

    private static bool TableExists(SqliteConnection conn, string tableName)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=$name;";
        cmd.Parameters.AddWithValue("$name", tableName);
        return Convert.ToInt64(cmd.ExecuteScalar() ?? 0L) > 0;
    }

    private static bool ColumnExists(SqliteConnection conn, string tableName, string colName)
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
        catch { }
        return (lv, chapter, questCnt);
    }

    public string GetBackupDir(string dbPath)
    {
        var dbDir = Path.GetDirectoryName(dbPath) ?? AppContext.BaseDirectory;
        return Path.Combine(dbDir, "backups");
    }

    public string Backup(string dbPath, string? label = null)
    {
        if (!File.Exists(dbPath))
            throw new FileNotFoundException("Không tìm thấy file DB để backup.", dbPath);

        var backupDir = GetBackupDir(dbPath);
        Directory.CreateDirectory(backupDir);

        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var suffix = string.IsNullOrWhiteSpace(label) ? string.Empty : $"_{label.Trim()}";
        var destPath = Path.Combine(backupDir, $"ao_offline_{stamp}{suffix}.db");

        SqliteConnection.ClearAllPools();
        var srcStr = new SqliteConnectionStringBuilder { DataSource = dbPath, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString();
        var dstStr = new SqliteConnectionStringBuilder { DataSource = destPath, Pooling = false }.ToString();
        using var src = new SqliteConnection(srcStr);
        using var dst = new SqliteConnection(dstStr);
        src.Open();
        dst.Open();
        src.BackupDatabase(dst);
        return destPath;
    }

    public void Restore(string backupPath, string dbPath)
    {
        if (!File.Exists(backupPath))
            throw new FileNotFoundException("Không tìm thấy file backup.", backupPath);

        var dir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        SqliteConnection.ClearAllPools();
        DeleteSidecars(dbPath);
        File.Copy(backupPath, dbPath, overwrite: true);
    }

    public string? ResetDatabase(string dbPath, bool createBackupFirst)
    {
        string? backupPath = null;
        if (File.Exists(dbPath) && createBackupFirst)
            backupPath = Backup(dbPath, "pre_reset");

        SqliteConnection.ClearAllPools();
        DeleteIfExists(dbPath);
        DeleteSidecars(dbPath);
        return backupPath;
    }

    private static void DeleteSidecars(string dbPath)
    {
        DeleteIfExists($"{dbPath}-wal");
        DeleteIfExists($"{dbPath}-shm");
    }

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path)) File.Delete(path);
    }
}
