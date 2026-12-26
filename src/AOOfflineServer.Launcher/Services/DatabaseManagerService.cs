using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Core.Storage;
using Microsoft.Data.Sqlite;

namespace AOOfflineServer.Launcher.Services;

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
            var stage = Gender == 0 ? Loc.T("LNC_ACC_STAGE_NEW", "New") : $"Lv.{Level} | Ch.{MainChapter}";
            return $"{tag}[#{Id}] {shownLabel} ({stage})";
        }
    }

    public static LauncherAccountInfo FromSummary(PlayerAccountSummary s) => new(
        s.Id, s.Label, s.Code, s.Guid, s.Name, s.Gender,
        s.Level, s.MainChapter, s.TutorialCount, s.QuestCount,
        s.IsActive, s.CreatedAt, s.UpdatedAt);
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
/// Thin Launcher facade over AOOfflineServer.Core.Storage.PlayerDatabase and AoAccountSavePackage.
/// Eliminates duplicate schema/CRUD/hash logic while preserving live HTTP sync against /admin/accounts/*.
/// </summary>
public sealed class DatabaseManagerService
{
    private static readonly JsonSerializerOptions PrettyJson = new() { WriteIndented = true };
    private static readonly JsonSerializerOptions CaseInsensitiveJson = new() { PropertyNameCaseInsensitive = true };
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(5) };

    public void EnsureSchema(string dbPath)
    {
        using var repo = new PlayerDatabase(dbPath);
    }

    public (long ActiveId, List<LauncherAccountInfo> Accounts) ListAccounts(string dbPath)
    {
        if (!File.Exists(dbPath)) return (0, []);
        try
        {
            using var repo = new PlayerDatabase(dbPath, readOnly: true);
            var raw = repo.ListAccounts();
            var list = raw.Select(LauncherAccountInfo.FromSummary).ToList();
            var activeId = list.FirstOrDefault(a => a.IsActive)?.Id ?? 0;
            if (activeId == 0 && list.Count == 1)
            {
                activeId = list[0].Id;
            }
            return (activeId, list);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[DB] ListAccounts failed: {ex.Message}");
            return (0, []);
        }
    }

    public (long ActiveId, List<LauncherAccountInfo> Accounts, DatabaseSummary Summary) InspectWithAccounts(string dbPath)
    {
        if (!File.Exists(dbPath))
        {
            return (0, [], new DatabaseSummary(false, 0, null, 0, Loc.T("LNC_DB_EMPTY_FMT", "No accounts yet — create one or import a save!"), 0, 0));
        }

        var fi = new FileInfo(dbPath);
        var (activeId, accounts) = ListAccounts(dbPath);
        if (accounts.Count == 0)
        {
            return (activeId, accounts, new DatabaseSummary(true, fi.Length, fi.LastWriteTime, 0, Loc.T("LNC_DB_EMPTY_FMT", "No accounts yet — create one or import a save!"), 0, 0));
        }

        var cur = accounts.FirstOrDefault(a => a.Id == activeId) ?? accounts.Last();
        var displayName = string.IsNullOrWhiteSpace(cur.Name) ? Loc.T("LNC_ACC_UNNAMED", "<Unnamed>") : cur.Name;
        var stage = cur.Gender == 0 ? Loc.T("LNC_ACC_STAGE_NEW_GEN0", "New (GEN=0)") : $"Lv.{cur.Level} | Ch.{cur.MainChapter} | GEN={cur.Gender}";
        var summary = Loc.F("LNC_DB_SUMMARY_FMT", "[{0}] {1} ({2}) | {3}\nTutorial: {4} flags | Quests: {5} | Total: {6} acc", cur.Label, displayName, cur.Code, stage, cur.TutorialCount, cur.QuestCount, accounts.Count);
        return (activeId, accounts, new DatabaseSummary(true, fi.Length, fi.LastWriteTime, accounts.Count, summary, cur.TutorialCount, cur.QuestCount));
    }

    public DatabaseSummary Inspect(string dbPath) => InspectWithAccounts(dbPath).Summary;

    public LauncherAccountInfo CreateAccount(string dbPath, string label, bool setActive = true)
    {
        var safeLabel = string.IsNullOrWhiteSpace(label) ? Loc.T("LNC_ACC_DEFAULT_NEW", "New Account") : label.Trim();
        using var repo = new PlayerDatabase(dbPath);
        var acc = repo.CreateAccount(safeLabel, setActive: setActive);
        return LauncherAccountInfo.FromSummary(repo.ListAccounts().First(a => a.Id == acc.Id));
    }

    public void SetActiveAccount(string dbPath, long accountId)
    {
        using var repo = new PlayerDatabase(dbPath);
        repo.SetActivePlayerId(accountId);
    }

    public void RenameAccount(string dbPath, long accountId, string label)
    {
        using var repo = new PlayerDatabase(dbPath);
        repo.RenameAccountLabel(accountId, label);
    }

    public void DeleteAccount(string dbPath, long accountId)
    {
        using var repo = new PlayerDatabase(dbPath);
        repo.DeleteAccount(accountId);
    }

    public string? ResetAccount(string dbPath, long accountId, bool backupJsonFirst)
    {
        string? backupPath = null;
        if (backupJsonFirst)
        {
            var dir = GetBackupDir(dbPath);
            Directory.CreateDirectory(dir);
            backupPath = Path.Combine(dir, $"account_{accountId}_{DateTime.Now:yyyyMMdd_HHmmss}_pre_reset.ao-save.json");
            ExportAccountToJson(dbPath, accountId, backupPath);
        }

        using var repo = new PlayerDatabase(dbPath);
        repo.ResetPlayer(accountId);
        return backupPath;
    }

    public AoAccountSavePackage ExportAccountPackage(string dbPath, long accountId)
    {
        if (!File.Exists(dbPath))
            throw new FileNotFoundException("Database file not found.", dbPath);

        using var repo = new PlayerDatabase(dbPath, readOnly: true);
        return repo.ExportAccountSave(accountId)
            ?? throw new InvalidOperationException($"Account ID={accountId} not found.");
    }

    public void ExportAccountToJson(string dbPath, long accountId, string outJsonPath)
    {
        var pkg = ExportAccountPackage(dbPath, accountId);
        var dir = Path.GetDirectoryName(outJsonPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(outJsonPath, JsonSerializer.Serialize(pkg, PrettyJson), new UTF8Encoding(false));
    }

    public List<AoAccountSavePackage> LoadSavePackagesFromFile(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException("Save file not found.", filePath);

        if (filePath.EndsWith(".db", StringComparison.OrdinalIgnoreCase))
        {
            var (_, list) = ListAccounts(filePath);
            if (list.Count == 0)
                throw new InvalidOperationException("Database contains no accounts.");
            return list.Select(a => ExportAccountPackage(filePath, a.Id)).ToList();
        }

        var json = File.ReadAllText(filePath, Encoding.UTF8);
        var pkg = JsonSerializer.Deserialize<AoAccountSavePackage>(json, CaseInsensitiveJson)
            ?? throw new InvalidOperationException("Unable to parse JSON save file.");
        AoAccountSavePackage.Validate(pkg);
        return [pkg];
    }

    public LauncherAccountInfo ImportPackageIntoDb(string dbPath, AoAccountSavePackage pkg, string? overrideLabel = null, bool setActive = true)
    {
        using var repo = new PlayerDatabase(dbPath);
        var acc = repo.ImportAccountSave(pkg, setActive: setActive, overwritePlayerId: 0, overrideLabel: overrideLabel);
        return LauncherAccountInfo.FromSummary(repo.ListAccounts().First(a => a.Id == acc.Id));
    }

    public async Task<bool> TryPostServerAccountAsync(int port, string route, object payload, CancellationToken ct = default)
    {
        try
        {
            using var resp = await _http.PostAsJsonAsync($"http://127.0.0.1:{port}{route}", payload, ct).ConfigureAwait(false);
            return resp.IsSuccessStatusCode;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[DB] TryPostServerAccountAsync({route}) failed: {ex.Message}");
            return false;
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
            throw new FileNotFoundException("Database file not found for backup.", dbPath);

        var backupDir = GetBackupDir(dbPath);
        Directory.CreateDirectory(backupDir);

        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var suffix = string.IsNullOrWhiteSpace(label) ? string.Empty : $"_{label.Trim()}";
        var destPath = Path.Combine(backupDir, $"ao_offline_{stamp}{suffix}.db");

        using var repo = new PlayerDatabase(dbPath, readOnly: true);
        repo.BackupToFile(destPath);
        return destPath;
    }

    public void Restore(string backupPath, string dbPath)
    {
        if (!File.Exists(backupPath))
            throw new FileNotFoundException("Backup file not found.", backupPath);

        var dir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        if (File.Exists(dbPath))
        {
            using var repo = new PlayerDatabase(dbPath, readOnly: true);
            repo.CheckpointAndClosePool();
        }
        SqliteConnection.ClearAllPools();
        DeleteSidecars(dbPath);
        File.Copy(backupPath, dbPath, overwrite: true);
    }

    public string? ResetDatabase(string dbPath, bool createBackupFirst)
    {
        string? backupPath = null;
        if (File.Exists(dbPath) && createBackupFirst)
            backupPath = Backup(dbPath, "pre_reset");

        if (File.Exists(dbPath))
        {
            using var repo = new PlayerDatabase(dbPath, readOnly: true);
            repo.CheckpointAndClosePool();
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

    public static (int Level, int MainChapter, int QuestCount) ParseStatePreview(string stateJson) =>
        PlayerDatabase.ParseStatePreview(stateJson);

    private static void DeleteIfExists(string path)
    {
        if (File.Exists(path)) File.Delete(path);
    }
}
