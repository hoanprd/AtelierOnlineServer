using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AOOfflineServer.Core.Diagnostics;

namespace AOOfflineServer.Config;

public sealed record CsvBackupInfo(
    string FileName,
    string TableName,
    string CreatedUtc,
    long SizeBytes);

public sealed record CsvMutationResult(
    bool Ok,
    IReadOnlyList<string> BackupFiles,
    int ReloadCount,
    string? Error);

/// <summary>
/// Thread-safe CSV backup, atomic writer, 20-backup rotation, and auto-rollback engine
/// for GM-editable tables (EventSchedule, AdventSeason, ShopCatalog, GachaBanner, GachaPool).
/// Always writes single UTF-8 BOM + CRLF + preserves the 2 original header rows verbatim.
/// </summary>
public sealed class CsvBackupService
{
    public const int MaxBackupsPerTable = 20;

    private static readonly UTF8Encoding Utf8Bom = new(encoderShouldEmitUTF8Identifier: true);
    private static readonly HashSet<string> EditableStems = new(StringComparer.OrdinalIgnoreCase)
    {
        "EventSchedule",
        "AdventSeason",
        "ShopCatalog",
        "GachaBanner",
        "GachaPool"
    };

    private static readonly Regex BackupFileRegex = new(
        @"^(?<stem>EventSchedule|AdventSeason|ShopCatalog|GachaBanner|GachaPool)_\d{8}_\d{6}_\d{3}\.csv$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly GameConfigStore _configStore;
    private readonly object _ioLock = new();

    public CsvBackupService(GameConfigStore configStore)
    {
        _configStore = configStore ?? throw new ArgumentNullException(nameof(configStore));
    }

    public string BackupDir => Path.Combine(_configStore.ConfigDir, "backups");

    public static bool IsEditableStem(string? stem) =>
        !string.IsNullOrWhiteSpace(stem) && EditableStems.Contains(stem);

    public CsvMutationResult WriteTableAtomic(string tableStem, Func<List<string>, List<string>> buildLines) =>
        WriteTablesAtomic([(tableStem, buildLines)]);

    public CsvMutationResult WriteTablesAtomic(IReadOnlyList<(string TableStem, Func<List<string>, List<string>> BuildLines)> mutations)
    {
        if (mutations.Count == 0)
            return new CsvMutationResult(false, [], _configStore.ReloadCount, "No table mutations supplied.");

        lock (_ioLock)
        {
            var createdBackups = new List<(string TablePath, string BackupPath, string BackupFileName)>();
            var tmpFiles = new List<string>();
            try
            {
                Directory.CreateDirectory(BackupDir);

                // Phase 1: validate, backup every target table, prepare staged *.gm.tmp files.
                var stagedWrites = new List<(string TmpPath, string TablePath)>(mutations.Count);
                foreach (var (stem, buildLines) in mutations)
                {
                    if (!IsEditableStem(stem))
                        return new CsvMutationResult(false, [], _configStore.ReloadCount, $"Table '{stem}' is not editable via GM Tool.");

                    var tablePath = Path.Combine(_configStore.TableDir, $"{stem}.csv");
                    if (!File.Exists(tablePath))
                        return new CsvMutationResult(false, [], _configStore.ReloadCount, $"Table file not found: {stem}.csv");

                    var backupFileName = CreateUniqueBackupFileName(stem);
                    var backupPath = Path.Combine(BackupDir, backupFileName);
                    File.Copy(tablePath, backupPath, overwrite: false);
                    createdBackups.Add((tablePath, backupPath, backupFileName));
                    RotateOldBackupsLocked(stem);

                    var existingLines = ReadCsvPhysicalLines(tablePath);
                    if (existingLines.Count < 2)
                        throw new InvalidOperationException($"{stem}.csv must contain at least 2 header rows.");

                    var newLines = buildLines(existingLines);
                    if (newLines.Count < 2)
                        throw new InvalidOperationException($"{stem}.csv mutation produced fewer than 2 header rows.");

                    var tmpPath = tablePath + ".gm.tmp";
                    tmpFiles.Add(tmpPath);
                    WriteCsvLinesBomCrlf(tmpPath, newLines);
                    stagedWrites.Add((tmpPath, tablePath));
                }

                // Phase 2: atomically swap every staged temp file into place.
                foreach (var (tmpPath, tablePath) in stagedWrites)
                {
                    File.Move(tmpPath, tablePath, overwrite: true);
                }
                tmpFiles.Clear();

                // Phase 3: synchronous strict reload; rollback every table on failure.
                var reload = _configStore.Reload();
                if (!reload.Ok)
                {
                    RollbackLocked(createdBackups);
                    return new CsvMutationResult(
                        false,
                        createdBackups.Select(b => b.BackupFileName).ToList(),
                        _configStore.ReloadCount,
                        reload.Error ?? "CSV reload failed; rolled back to previous backup.");
                }

                return new CsvMutationResult(
                    true,
                    createdBackups.Select(b => b.BackupFileName).ToList(),
                    reload.ReloadCount,
                    null);
            }
            catch (Exception ex)
            {
                foreach (var tmp in tmpFiles)
                {
                    try { if (File.Exists(tmp)) File.Delete(tmp); }
                    catch (Exception delEx) { AoDiag.Warn("CSV-BKP", $"Failed to delete temp file {tmp}", delEx); }
                }
                if (createdBackups.Count > 0)
                {
                    RollbackLocked(createdBackups);
                }
                return new CsvMutationResult(
                    false,
                    createdBackups.Select(b => b.BackupFileName).ToList(),
                    _configStore.ReloadCount,
                    ex.Message);
            }
        }
    }

    public List<CsvBackupInfo> ListBackups(string? tableFilter = null)
    {
        lock (_ioLock)
        {
            if (!Directory.Exists(BackupDir)) return [];
            var filterStem = string.IsNullOrWhiteSpace(tableFilter)
                ? string.Empty
                : tableFilter.Trim().EndsWith(".csv", StringComparison.OrdinalIgnoreCase)
                    ? tableFilter.Trim()[..^4]
                    : tableFilter.Trim();

            var list = new List<CsvBackupInfo>();
            foreach (var full in Directory.EnumerateFiles(BackupDir, "*.csv"))
            {
                var fileName = Path.GetFileName(full);
                var m = BackupFileRegex.Match(fileName);
                if (!m.Success) continue;
                var stem = m.Groups["stem"].Value;
                if (!string.IsNullOrEmpty(filterStem) && !stem.Equals(filterStem, StringComparison.OrdinalIgnoreCase))
                    continue;
                var fi = new FileInfo(full);
                list.Add(new CsvBackupInfo(
                    fileName,
                    $"{stem}.csv",
                    fi.CreationTimeUtc.ToString("O", CultureInfo.InvariantCulture),
                    fi.Length));
            }
            return list
                .OrderByDescending(b => b.FileName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
    }

    public (bool Ok, string TableName, string PreRestoreBackup, int ReloadCount, string? Error) RestoreBackup(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
            return (false, string.Empty, string.Empty, _configStore.ReloadCount, "fileName is required.");

        var trimmed = fileName.Trim();
        var match = BackupFileRegex.Match(trimmed);
        if (!match.Success || trimmed.Contains('/') || trimmed.Contains('\\') || trimmed.Contains("..", StringComparison.Ordinal))
            return (false, string.Empty, string.Empty, _configStore.ReloadCount, "Invalid backup fileName (path traversal or unrecognized table pattern).");

        var stem = match.Groups["stem"].Value;
        var tableName = $"{stem}.csv";

        lock (_ioLock)
        {
            var backupSrc = Path.GetFullPath(Path.Combine(BackupDir, trimmed));
            var backupRoot = Path.GetFullPath(BackupDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!backupSrc.StartsWith(backupRoot, StringComparison.OrdinalIgnoreCase) || !File.Exists(backupSrc))
                return (false, tableName, string.Empty, _configStore.ReloadCount, $"Backup file not found: {trimmed}");

            var tablePath = Path.Combine(_configStore.TableDir, tableName);
            var preBackupName = string.Empty;
            var created = new List<(string TablePath, string BackupPath, string BackupFileName)>();
            try
            {
                Directory.CreateDirectory(BackupDir);
                if (File.Exists(tablePath))
                {
                    preBackupName = CreateUniqueBackupFileName(stem);
                    var preBackupPath = Path.Combine(BackupDir, preBackupName);
                    File.Copy(tablePath, preBackupPath, overwrite: false);
                    created.Add((tablePath, preBackupPath, preBackupName));
                    RotateOldBackupsLocked(stem);
                }

                var tmpPath = tablePath + ".gm.tmp";
                File.Copy(backupSrc, tmpPath, overwrite: true);
                File.Move(tmpPath, tablePath, overwrite: true);

                var reload = _configStore.Reload();
                if (!reload.Ok)
                {
                    if (created.Count > 0) RollbackLocked(created);
                    return (false, tableName, preBackupName, _configStore.ReloadCount, reload.Error ?? "Restore failed reload; rolled back.");
                }

                return (true, tableName, preBackupName, reload.ReloadCount, null);
            }
            catch (Exception ex)
            {
                if (created.Count > 0) RollbackLocked(created);
                return (false, tableName, preBackupName, _configStore.ReloadCount, ex.Message);
            }
        }
    }

    public int CountBackups()
    {
        lock (_ioLock)
        {
            if (!Directory.Exists(BackupDir)) return 0;
            return Directory.EnumerateFiles(BackupDir, "*.csv")
                .Count(f => BackupFileRegex.IsMatch(Path.GetFileName(f)));
        }
    }

    private string CreateUniqueBackupFileName(string stem)
    {
        for (var i = 0; i < 20; i++)
        {
            var stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
            var name = $"{stem}_{stamp}.csv";
            var path = Path.Combine(BackupDir, name);
            if (!File.Exists(path)) return name;
            Thread.Sleep(2);
        }
        throw new IOException($"Could not allocate a unique timestamped backup filename for {stem}.csv.");
    }

    private void RotateOldBackupsLocked(string stem)
    {
        var files = Directory.EnumerateFiles(BackupDir, $"{stem}_*.csv")
            .Select(p => Path.GetFileName(p))
            .Where(n => BackupFileRegex.IsMatch(n) && n.StartsWith(stem + "_", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var stale in files.Skip(MaxBackupsPerTable))
        {
            try
            {
                File.Delete(Path.Combine(BackupDir, stale));
            }
            catch (Exception ex)
            {
                AoDiag.Warn("CSV-BKP", $"Failed to rotate old backup {stale}", ex);
            }
        }
    }

    private void RollbackLocked(IReadOnlyList<(string TablePath, string BackupPath, string BackupFileName)> backups)
    {
        foreach (var (tablePath, backupPath, _) in backups)
        {
            try
            {
                if (File.Exists(backupPath))
                {
                    var tmp = tablePath + ".gm.tmp";
                    File.Copy(backupPath, tmp, overwrite: true);
                    File.Move(tmp, tablePath, overwrite: true);
                }
            }
            catch (Exception ex)
            {
                AoDiag.Warn("CSV-BKP", $"Rollback copy failed for {tablePath}", ex);
            }
        }
        try { _configStore.Reload(); }
        catch (Exception ex) { AoDiag.Warn("CSV-BKP", "Rollback reload failed", ex); }
    }

    public static List<string> ReadCsvPhysicalLines(string path)
    {
        // Strip leading BOM automatically via StreamReader(detectEncodingFromByteOrderMarks: true).
        var text = File.ReadAllText(path, Encoding.UTF8);
        if (text.Length > 0 && text[0] == '\uFEFF') text = text[1..];
        var lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\r", "\n", StringComparison.Ordinal).Split('\n').ToList();
        while (lines.Count > 2 && string.IsNullOrEmpty(lines[^1]))
        {
            lines.RemoveAt(lines.Count - 1);
        }
        return lines;
    }

    public static void WriteCsvLinesBomCrlf(string path, IReadOnlyList<string> lines)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < lines.Count; i++)
        {
            if (i > 0) sb.Append("\r\n");
            sb.Append(lines[i]);
        }
        sb.Append("\r\n");
        File.WriteAllText(path, sb.ToString(), Utf8Bom);
    }

    public static List<string> SplitCsvLine(string line)
    {
        var result = new List<string>();
        var sb = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (ch == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    sb.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (ch == ',' && !inQuotes)
            {
                result.Add(sb.ToString());
                sb.Clear();
            }
            else
            {
                sb.Append(ch);
            }
        }
        result.Add(sb.ToString());
        return result;
    }

    public static string JoinCsvLine(IEnumerable<string> cols) =>
        string.Join(",", cols.Select(c =>
        {
            var safe = (c ?? string.Empty).Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
            return safe.Contains(',') || safe.Contains('"')
                ? "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
                : safe;
        }));
}
