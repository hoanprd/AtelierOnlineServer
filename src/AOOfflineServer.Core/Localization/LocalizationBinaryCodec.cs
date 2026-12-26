using System.Text;
using System.Text.Json;
using AOOfflineServer.Core.Crypto;

namespace AOOfflineServer.Core.Localization;

/// <summary>
/// Shared RFC-4180 CSV and AES-256-CBC/GZip loc_table.bin codec used by both
/// AOOfflineServer and AOOfflineServer.Launcher.
/// </summary>
public static class LocalizationBinaryCodec
{
    public static Dictionary<string, (string Jp, string En, string Vi)> LoadFromCsv(
        string path,
        Func<string, bool> keyPrefixFilter)
    {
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
            if (!keyPrefixFilter(line)) continue;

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

    public static Dictionary<string, (string Jp, string En, string Vi)> LoadFromBin(
        string path,
        Func<string, bool>? keyFilter = null)
    {
        var raw = AoFileCrypto.DecryptToRawBytes(File.ReadAllBytes(path));
        using var doc = JsonDocument.Parse(raw);
        var dict = new Dictionary<string, (string, string, string)>(StringComparer.Ordinal);
        if (doc.RootElement.TryGetProperty("entries", out var entriesEl) && entriesEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in entriesEl.EnumerateObject())
            {
                if (keyFilter is not null && !keyFilter(prop.Name)) continue;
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
