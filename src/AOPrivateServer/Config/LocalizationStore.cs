using System.Text;
using System.Text.Json;
using AOPrivateServer.Assets;

namespace AOPrivateServer.Config;

/// <summary>
/// Thread-safe localization store serving JP / EN / VI runtime strings (LNC_*, SRV_*, UI_*).
/// Loads from localization/Localization.csv when present (Dev / H2 editable Release),
/// otherwise decrypts localization/compiled/loc_table.bin (AoFileCrypto AES-256-CBC + GZip).
/// Missing EN entries always fall back cleanly to JP / provided fallback string.
/// </summary>
public sealed class LocalizationStore
{
    private static readonly object DefaultLock = new();
    private static LocalizationStore? _default;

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

    public static LocalizationStore Default
    {
        get
        {
            if (_default is not null) return _default;
            lock (DefaultLock)
            {
                _default ??= new LocalizationStore(
                    AoPathResolver.ResolveRepoOrEnvPath(null, "AO_LOCALIZATION_DIR", "localization"),
                    "jp");
                return _default;
            }
        }
    }

    public static void SetDefault(LocalizationStore store)
    {
        lock (DefaultLock)
        {
            _default = store;
        }
    }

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
                    _entries = LoadFromCsv(CsvPath);
                    SourceMode = "CSV";
                    LastError = null;
                    return;
                }

                if (File.Exists(CompiledBinPath))
                {
                    _entries = LoadFromBin(CompiledBinPath);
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
            }
        }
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
        catch
        {
            try { return string.Format(fallbackJpFormat, args); }
            catch { return tpl; }
        }
    }

    public static string UnescapeCsvValue(string s)
    {
        if (string.IsNullOrEmpty(s) || !s.Contains('\\')) return s;
        var sb = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            var c = s[i];
            if (c == '\\' && i + 1 < s.Length)
            {
                var nx = s[i + 1];
                if (nx == 'n') { sb.Append('\n'); i++; continue; }
                if (nx == 'r') { sb.Append('\r'); i++; continue; }
                if (nx == '\\') { sb.Append('\\'); i++; continue; }
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static Dictionary<string, (string Jp, string En, string Vi)> LoadFromCsv(string path)
    {
        // Only load LNC_*, SRV_*, UI_* at server runtime to keep RAM footprint tiny and startup fast.
        var dict = new Dictionary<string, (string, string, string)>(StringComparer.Ordinal);
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

        bool headerSkipped = false;
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (!headerSkipped)
            {
                headerSkipped = true;
                continue;
            }
            if (string.IsNullOrWhiteSpace(line)) continue;

            // Fast-path filter before full RFC-4180 parse (skip most MST_*, ADV_*, APK_*).
            if (!line.StartsWith("SRV_", StringComparison.Ordinal)
                && !line.StartsWith("LNC_", StringComparison.Ordinal)
                && !line.StartsWith("UI_", StringComparison.Ordinal)
                && !line.StartsWith("MST_gateInfo_", StringComparison.Ordinal)
                && !line.StartsWith("MST_chara_", StringComparison.Ordinal)
                && !line.StartsWith("MST_quest_", StringComparison.Ordinal)
                && !line.StartsWith("MST_wealth_", StringComparison.Ordinal)
                && !line.StartsWith("MST_item_", StringComparison.Ordinal)
                && !line.StartsWith("\"SRV_", StringComparison.Ordinal)
                && !line.StartsWith("\"LNC_", StringComparison.Ordinal)
                && !line.StartsWith("\"UI_", StringComparison.Ordinal)
                && !line.StartsWith("\"MST_gateInfo_", StringComparison.Ordinal)
                && !line.StartsWith("\"MST_chara_", StringComparison.Ordinal)
                && !line.StartsWith("\"MST_quest_", StringComparison.Ordinal)
                && !line.StartsWith("\"MST_wealth_", StringComparison.Ordinal)
                && !line.StartsWith("\"MST_item_", StringComparison.Ordinal))
            {
                continue;
            }

            var cols = ParseRfc4180Line(line);
            if (cols.Count == 0 || string.IsNullOrWhiteSpace(cols[0])) continue;
            var id = cols[0].Trim();
            var jp = cols.Count > 1 ? UnescapeCsvValue(cols[1]) : string.Empty;
            var en = cols.Count > 2 ? UnescapeCsvValue(cols[2]) : string.Empty;
            var vi = cols.Count > 3 ? UnescapeCsvValue(cols[3]) : string.Empty;
            dict[id] = (jp, en, vi);
        }
        return dict;
    }

    private static Dictionary<string, (string Jp, string En, string Vi)> LoadFromBin(string path)
    {
        var raw = AoFileCrypto.DecryptToRawBytes(File.ReadAllBytes(path));
        using var doc = JsonDocument.Parse(raw);
        var dict = new Dictionary<string, (string, string, string)>(StringComparer.Ordinal);
        if (doc.RootElement.TryGetProperty("entries", out var entriesEl) && entriesEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in entriesEl.EnumerateObject())
            {
                if (prop.Value.ValueKind != JsonValueKind.Array) continue;
                var arr = prop.Value;
                var jp = arr.GetArrayLength() > 0 ? arr[0].GetString() ?? string.Empty : string.Empty;
                var en = arr.GetArrayLength() > 1 ? arr[1].GetString() ?? string.Empty : string.Empty;
                var vi = arr.GetArrayLength() > 2 ? arr[2].GetString() ?? string.Empty : string.Empty;
                dict[prop.Name] = (jp, en, vi);
            }
        }
        return dict;
    }

    public static List<string> ParseRfc4180Line(string line)
    {
        var cols = new List<string>(4);
        var sb = new StringBuilder();
        bool inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        sb.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            else
            {
                if (c == ',')
                {
                    cols.Add(sb.ToString());
                    sb.Clear();
                }
                else if (c == '"' && sb.Length == 0)
                {
                    inQuotes = true;
                }
                else
                {
                    sb.Append(c);
                }
            }
        }
        cols.Add(sb.ToString());
        return cols;
    }
}
