using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace AOPrivateServer.Launcher.Services;

public sealed record DatabaseSummary(
    bool Exists,
    long FileSizeBytes,
    DateTime? LastModified,
    int PlayerCount,
    string PlayerSummary,
    int TutorialFlagCount,
    int ActiveQuestCount);

/// <summary>
/// Reads, backs up, restores, and resets ao_private.db without holding persistent locks on SQLite files.
/// </summary>
public sealed class DatabaseManagerService
{
    public DatabaseSummary Inspect(string dbPath)
    {
        if (!File.Exists(dbPath))
        {
            return new DatabaseSummary(false, 0, null, 0, "Chưa có DB (Lần vào game tới sẽ chạy từ bước Tạo nhân vật)", 0, 0);
        }

        var fi = new FileInfo(dbPath);
        try
        {
            var connStr = new SqliteConnectionStringBuilder
            {
                DataSource = dbPath,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString();

            using var conn = new SqliteConnection(connStr);
            conn.Open();

            int playerCount = 0;
            using (var cntCmd = conn.CreateCommand())
            {
                cntCmd.CommandText = "SELECT COUNT(*) FROM players;";
                playerCount = Convert.ToInt32(cntCmd.ExecuteScalar() ?? 0);
            }

            if (playerCount == 0)
            {
                return new DatabaseSummary(true, fi.Length, fi.LastWriteTime, 0, "DB trống (0 player - Sẽ tạo nhân vật mới)", 0, 0);
            }

            long pid = 0;
            string code = string.Empty;
            string name = string.Empty;
            int gender = 0;
            string stateJson = string.Empty;

            using (var pCmd = conn.CreateCommand())
            {
                pCmd.CommandText = "SELECT id, code, name, gender, state_json FROM players ORDER BY id DESC LIMIT 1;";
                using var r = pCmd.ExecuteReader();
                if (r.Read())
                {
                    pid = r.GetInt64(0);
                    code = r.IsDBNull(1) ? string.Empty : r.GetString(1);
                    name = r.IsDBNull(2) ? string.Empty : r.GetString(2);
                    gender = r.IsDBNull(3) ? 0 : r.GetInt32(3);
                    stateJson = r.IsDBNull(4) ? string.Empty : r.GetString(4);
                }
            }

            int tutoCount = 0;
            using (var tCmd = conn.CreateCommand())
            {
                tCmd.CommandText = "SELECT COUNT(*) FROM player_tutorials WHERE player_id = $pid AND finished <> 0;";
                tCmd.Parameters.AddWithValue("$pid", pid);
                tutoCount = Convert.ToInt32(tCmd.ExecuteScalar() ?? 0);
            }

            int questCount = 0;
            if (!string.IsNullOrWhiteSpace(stateJson))
            {
                try
                {
                    using var doc = JsonDocument.Parse(stateJson);
                    if (doc.RootElement.TryGetProperty("Quests", out var qEl) && qEl.ValueKind == JsonValueKind.Array)
                    {
                        questCount = qEl.GetArrayLength();
                    }
                }
                catch
                {
                    // Ignore malformed state JSON summary
                }
            }

            var displayName = string.IsNullOrWhiteSpace(name) ? "<Chưa đặt tên>" : name;
            var genLabel = gender == 0 ? "Chưa tạo ngoại hình (GEN=0)" : $"GEN={gender}";
            var summary = $"ID={pid} | {displayName} ({code}) | {genLabel} | Tutorial: {tutoCount} flags | Quests: {questCount}";
            return new DatabaseSummary(true, fi.Length, fi.LastWriteTime, playerCount, summary, tutoCount, questCount);
        }
        catch (Exception ex)
        {
            return new DatabaseSummary(true, fi.Length, fi.LastWriteTime, 0, $"Không đọc được chi tiết DB: {ex.Message}", 0, 0);
        }
    }

    public string GetBackupDir(string dbPath)
    {
        var dbDir = Path.GetDirectoryName(dbPath) ?? AppContext.BaseDirectory;
        return Path.Combine(dbDir, "backups");
    }

    public string Backup(string dbPath, string? label = null)
    {
        if (!File.Exists(dbPath))
        {
            throw new FileNotFoundException("Không tìm thấy file DB để backup.", dbPath);
        }

        var backupDir = GetBackupDir(dbPath);
        Directory.CreateDirectory(backupDir);

        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var suffix = string.IsNullOrWhiteSpace(label) ? string.Empty : $"_{label.Trim()}";
        var destPath = Path.Combine(backupDir, $"ao_private_{stamp}{suffix}.db");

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
        {
            throw new FileNotFoundException("Không tìm thấy file backup.", backupPath);
        }

        var dir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        SqliteConnection.ClearAllPools();
        DeleteSidecars(dbPath);
        File.Copy(backupPath, dbPath, overwrite: true);
    }

    public string? ResetDatabase(string dbPath, bool createBackupFirst)
    {
        string? backupPath = null;
        if (File.Exists(dbPath) && createBackupFirst)
        {
            backupPath = Backup(dbPath, "pre_reset");
        }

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
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
