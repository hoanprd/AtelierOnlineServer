using System.Text;
using AOOfflineServer.Core.Localization;

namespace AOOfflineServer.Launcher.Services;

/// <summary>
/// Standalone localization service for WinForms Launcher (EN-only UI; Game: jp/en).
/// Delegates RFC-4180 CSV and AES-256-CBC/GZip loc_table.bin decoding to AOOfflineServer.Core.
/// </summary>
public static class Loc
{
    private static Dictionary<string, (string Jp, string En, string Vi)> _entries = new(StringComparer.Ordinal);
    private static string _uiLang = "en";
    private static string _gameLang = "jp";
    private static string _mode = "jp";

    public static string CurrentMode => _mode;
    public static string UiLanguage => _uiLang;
    public static string GameLanguage => _gameLang;

    public static (string UiLang, string GameLang) ParseMode(string? raw)
    {
        return ("en", NormalizeMode(raw));
    }

    public static string NormalizeMode(string? raw)
    {
        return (raw?.Trim().ToLowerInvariant()) switch
        {
            "en" or "vi-en" => "en",
            _ => "jp"
        };
    }

    public static string ModeDisplayName(string mode) => NormalizeMode(mode) switch
    {
        "en" => "English",
        _ => "日本語 (Japanese)"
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
                _entries = LocalizationBinaryCodec.LoadFromCsv(
                    csvPath,
                    line => line.StartsWith("LNC_", StringComparison.Ordinal) || line.StartsWith("\"LNC_", StringComparison.Ordinal));
                return;
            }
            if (File.Exists(binPath))
            {
                _entries = LocalizationBinaryCodec.LoadFromBin(
                    binPath,
                    key => key.StartsWith("LNC_", StringComparison.Ordinal));
                return;
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Loc] Failed loading localization files: {ex.Message}");
        }
        _entries = new Dictionary<string, (string, string, string)>(StringComparer.Ordinal);
    }

    public static string T(string idText, string fallback)
    {
        if (!_entries.TryGetValue(idText, out var row))
            return fallback;

        var chosen = !string.IsNullOrEmpty(row.En) ? row.En : row.Jp;
        return !string.IsNullOrEmpty(chosen) ? chosen : fallback;
    }

    public static string F(string idText, string fallbackFormat, params object[] args)
    {
        var tpl = T(idText, fallbackFormat);
        try { return string.Format(tpl, args); }
        catch (FormatException ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Loc] Format error for '{idText}': {ex.Message}");
            try { return string.Format(fallbackFormat, args); }
            catch (FormatException) { return tpl; }
        }
    }
}
