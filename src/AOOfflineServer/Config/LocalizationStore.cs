using AOOfflineServer.Core.Diagnostics;
using AOOfflineServer.Core.Localization;
using AOOfflineServer.Core.Paths;

namespace AOOfflineServer.Config;

public interface ILocalizationProvider
{
    string LocalizationDir { get; }
    string ActiveLanguage { get; }
    bool IsEnglish { get; }
    int EntryCount { get; }
    string SourceMode { get; }
    string? LastError { get; }
    void Reload(string? languageOverride = null);
    bool TryT(string idText, out string localized);
    bool TryGetEntry(string idText, out string jp, out string en)
    {
        jp = string.Empty;
        en = string.Empty;
        return false;
    }
    string T(string idText, string fallbackJp);
    string Format(string idText, string fallbackJpFormat, params object[] args);
}

/// <summary>
/// Thread-safe localization store serving JP / EN / VI runtime strings (LNC_*, SRV_*, UI_*, MST_*).
/// Delegates RFC-4180 CSV and AES-256-CBC/GZip loc_table.bin decoding to AOOfflineServer.Core.
/// </summary>
public sealed class LocalizationStore : ILocalizationProvider
{
    private readonly object _reloadLock = new();
    private volatile Dictionary<string, (string Jp, string En, string Vi)> _entries = new(StringComparer.Ordinal);
    private volatile string _activeLanguage = "jp";

    public string LocalizationDir { get; }
    public string CsvPath => Path.Combine(LocalizationDir, "Localization.csv");
    public string CompiledBinPath => Path.Combine(LocalizationDir, "compiled", "loc_table.bin");
    public string ActiveLanguage => _activeLanguage;
    public bool IsEnglish => string.Equals(_activeLanguage, "en", StringComparison.OrdinalIgnoreCase);
    public int EntryCount => _entries.Count;
    public string SourceMode { get; private set; } = "Empty";
    public string? LastError { get; private set; }

    public static string NormalizeLanguage(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "jp";
        var norm = raw.Trim().ToLowerInvariant();
        return norm switch
        {
            "en" or "english" or "vi-en" => "en",
            _ => "jp"
        };
    }

    public LocalizationStore(string localizationDir, string language = "jp")
    {
        LocalizationDir = Path.GetFullPath(localizationDir);
        _activeLanguage = NormalizeLanguage(language);
        Reload(_activeLanguage);
    }

    public void Reload(string? languageOverride = null)
    {
        lock (_reloadLock)
        {
            if (!string.IsNullOrWhiteSpace(languageOverride))
            {
                _activeLanguage = NormalizeLanguage(languageOverride);
            }

            try
            {
                if (File.Exists(CsvPath))
                {
                    _entries = LocalizationBinaryCodec.LoadFromCsv(CsvPath, IsRuntimeCsvLine);
                    SourceMode = "CSV";
                    LastError = null;
                    return;
                }

                if (File.Exists(CompiledBinPath))
                {
                    _entries = LocalizationBinaryCodec.LoadFromBin(CompiledBinPath);
                    SourceMode = "BIN";
                    LastError = null;
                    return;
                }

                _entries = new Dictionary<string, (string, string, string)>(StringComparer.Ordinal);
                SourceMode = "Missing";
                LastError = null;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                SourceMode = "Error";
                AoDiag.Warn("Loc", "Failed loading localization table", ex);
            }
        }
    }

    public bool TryT(string idText, out string localized)
    {
        if (IsEnglish && _entries.TryGetValue(idText, out var row) && !string.IsNullOrEmpty(row.En))
        {
            localized = row.En;
            return true;
        }
        localized = string.Empty;
        return false;
    }

    public bool TryGetEntry(string idText, out string jp, out string en)
    {
        if (_entries.TryGetValue(idText, out var row))
        {
            jp = row.Jp ?? string.Empty;
            en = row.En ?? string.Empty;
            return true;
        }
        jp = string.Empty;
        en = string.Empty;
        return false;
    }

    public string T(string idText, string fallbackJp)
    {
        if (!IsEnglish) return fallbackJp;
        if (_entries.TryGetValue(idText, out var row))
        {
            if (!string.IsNullOrEmpty(row.En)) return row.En;
            if (!string.IsNullOrEmpty(row.Jp)) return row.Jp;
        }
        return fallbackJp;
    }

    public string Format(string idText, string fallbackJpFormat, params object[] args)
    {
        var tpl = T(idText, fallbackJpFormat);
        try
        {
            return string.Format(tpl, args);
        }
        catch (FormatException ex)
        {
            AoDiag.Warn("Loc", $"Invalid format string for '{idText}'", ex);
            try { return string.Format(fallbackJpFormat, args); }
            catch (FormatException) { return tpl; }
        }
    }

    private static bool IsRuntimeCsvLine(string line) =>
        line.StartsWith("SRV_", StringComparison.Ordinal)
        || line.StartsWith("LNC_", StringComparison.Ordinal)
        || line.StartsWith("UI_", StringComparison.Ordinal)
        || line.StartsWith("MST_gateInfo_", StringComparison.Ordinal)
        || line.StartsWith("MST_chara_", StringComparison.Ordinal)
        || line.StartsWith("MST_quest_", StringComparison.Ordinal)
        || line.StartsWith("MST_wealth_", StringComparison.Ordinal)
        || line.StartsWith("MST_item_", StringComparison.Ordinal)
        || line.StartsWith("MST_skill_", StringComparison.Ordinal)
        || line.StartsWith("MST_degree_", StringComparison.Ordinal)
        || line.StartsWith("\"SRV_", StringComparison.Ordinal)
        || line.StartsWith("\"LNC_", StringComparison.Ordinal)
        || line.StartsWith("\"UI_", StringComparison.Ordinal)
        || line.StartsWith("\"MST_gateInfo_", StringComparison.Ordinal)
        || line.StartsWith("\"MST_chara_", StringComparison.Ordinal)
        || line.StartsWith("\"MST_quest_", StringComparison.Ordinal)
        || line.StartsWith("\"MST_wealth_", StringComparison.Ordinal)
        || line.StartsWith("\"MST_item_", StringComparison.Ordinal)
        || line.StartsWith("\"MST_skill_", StringComparison.Ordinal)
        || line.StartsWith("\"MST_degree_", StringComparison.Ordinal);

    // Keep static helpers temporarily forwarding to Core for callers/tests
    public static string UnescapeCsvValue(string s) => LocalizationBinaryCodec.UnescapeCsvValue(s);
    public static List<string> ParseRfc4180Line(string line) => LocalizationBinaryCodec.ParseRfc4180Line(line);
}
