using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace AOPrivateServer.Launcher.Services;

/// <summary>
/// Standalone localization service for WinForms Launcher (supports UI: vi/en/jp, Game: jp/en).
/// Loads LNC_* strings from localization/Localization.csv (preferred editable source) or
/// decrypts localization/compiled/loc_table.bin (AoFileCrypto AES-256-CBC + GZip).
/// </summary>
public static class Loc
{
    private const string CryptoSalt = "jIH1XFsFaxbiIe1a";
    private const string CryptoPassword = "EO87fRAJE7F2DVlv";
    private const int CryptoIterations = 327;

    private static Dictionary<string, (string Jp, string En, string Vi)> _entries = new(StringComparer.Ordinal);
    private static string _uiLang = "vi";
    private static string _gameLang = "jp";
    private static string _mode = "vi-jp";

    public static string CurrentMode => _mode;
    public static string UiLanguage => _uiLang;
    public static string GameLanguage => _gameLang;

    public static (string UiLang, string GameLang) ParseMode(string? raw)
    {
        return (raw?.Trim().ToLowerInvariant()) switch
        {
            "vi-en" => ("vi", "en"),
            "en" => ("en", "en"),
            "jp" => ("jp", "jp"),
            _ => ("vi", "jp")
        };
    }

    public static string NormalizeMode(string? raw)
    {
        return (raw?.Trim().ToLowerInvariant()) switch
        {
            "vi-en" => "vi-en",
            "en" => "en",
            "jp" => "jp",
            _ => "vi-jp"
        };
    }

    public static string ModeDisplayName(string mode) => NormalizeMode(mode) switch
    {
        "vi-en" => "Tiếng Việt (Game: EN)",
        "en" => "English (EN Full)",
        "jp" => "日本語 (JP Original)",
        _ => "Tiếng Việt (Game: JP)"
    };

    public static void Initialize(string appRoot, string? languageMode)
    {
        _mode = NormalizeMode(languageMode);
        (_uiLang, _gameLang) = ParseMode(_mode);

        var locDir = Path.Combine(appRoot, "localization");
        var csvPath = Path.Combine(locDir, "Localization.csv");
        var binPath = Path.Combine(locDir, "compiled", "loc_table.bin");

        try
        {
            if (File.Exists(csvPath))
            {
                _entries = LoadFromCsv(csvPath);
                return;
            }
            if (File.Exists(binPath))
            {
                _entries = LoadFromBin(binPath);
                return;
            }
        }
        catch
        {
            // Keep fallbacks intact if localization file is temporarily unreadable
        }
        _entries = new Dictionary<string, (string, string, string)>(StringComparer.Ordinal);
    }

    public static string T(string idText, string fallback)
    {
        if (!_entries.TryGetValue(idText, out var row))
            return fallback;

        var chosen = _uiLang switch
        {
            "jp" => row.Jp,
            "en" => row.En,
            _ => row.Vi
        };
        if (!string.IsNullOrEmpty(chosen)) return chosen;
        if (!string.IsNullOrEmpty(row.En)) return row.En;
        if (!string.IsNullOrEmpty(row.Jp)) return row.Jp;
        return fallback;
    }

    public static string F(string idText, string fallbackFormat, params object[] args)
    {
        var tpl = T(idText, fallbackFormat);
        try { return string.Format(tpl, args); }
        catch
        {
            try { return string.Format(fallbackFormat, args); }
            catch { return tpl; }
        }
    }

    private static Dictionary<string, (string Jp, string En, string Vi)> LoadFromCsv(string path)
    {
        var dict = new Dictionary<string, (string, string, string)>(StringComparer.Ordinal);
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var reader = new StreamReader(fs, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

        bool header = true;
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            if (header) { header = false; continue; }
            if (!line.StartsWith("LNC_", StringComparison.Ordinal) && !line.StartsWith("\"LNC_", StringComparison.Ordinal))
                continue;
            var cols = ParseRfc4180(line);
            if (cols.Count == 0 || string.IsNullOrWhiteSpace(cols[0])) continue;
            var jp = cols.Count > 1 ? Unescape(cols[1]) : string.Empty;
            var en = cols.Count > 2 ? Unescape(cols[2]) : string.Empty;
            var vi = cols.Count > 3 ? Unescape(cols[3]) : string.Empty;
            dict[cols[0].Trim()] = (jp, en, vi);
        }
        return dict;
    }

    private static Dictionary<string, (string Jp, string En, string Vi)> LoadFromBin(string path)
    {
        var encrypted = File.ReadAllBytes(path);
        var saltBytes = Encoding.UTF8.GetBytes(CryptoSalt);
#pragma warning disable SYSLIB0041
        using var kdf = new Rfc2898DeriveBytes(CryptoPassword, saltBytes, CryptoIterations);
#pragma warning restore SYSLIB0041
        var key = kdf.GetBytes(32);
        var iv = kdf.GetBytes(16);

        using var aes = Aes.Create();
        aes.KeySize = 256;
        aes.BlockSize = 128;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        aes.Key = key;
        aes.IV = iv;

        using var dec = aes.CreateDecryptor();
        var gzBytes = dec.TransformFinalBlock(encrypted, 0, encrypted.Length);
        using var input = new MemoryStream(gzBytes);
        using var gz = new GZipStream(input, CompressionMode.Decompress);
        using var outMs = new MemoryStream();
        gz.CopyTo(outMs);

        using var doc = JsonDocument.Parse(outMs.ToArray());
        var dict = new Dictionary<string, (string, string, string)>(StringComparer.Ordinal);
        if (doc.RootElement.TryGetProperty("entries", out var entriesEl) && entriesEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in entriesEl.EnumerateObject())
            {
                if (!prop.Name.StartsWith("LNC_", StringComparison.Ordinal)) continue;
                var arr = prop.Value;
                if (arr.ValueKind != JsonValueKind.Array) continue;
                var jp = arr.GetArrayLength() > 0 ? arr[0].GetString() ?? string.Empty : string.Empty;
                var en = arr.GetArrayLength() > 1 ? arr[1].GetString() ?? string.Empty : string.Empty;
                var vi = arr.GetArrayLength() > 2 ? arr[2].GetString() ?? string.Empty : string.Empty;
                dict[prop.Name] = (jp, en, vi);
            }
        }
        return dict;
    }

    private static string Unescape(string s)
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

    private static List<string> ParseRfc4180(string line)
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
                    if (i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else inQuotes = false;
                }
                else sb.Append(c);
            }
            else
            {
                if (c == ',') { cols.Add(sb.ToString()); sb.Clear(); }
                else if (c == '"' && sb.Length == 0) inQuotes = true;
                else sb.Append(c);
            }
        }
        cols.Add(sb.ToString());
        return cols;
    }
}
