using System.Globalization;
using System.Text;

namespace AOPrivateServer.Config;

/// <summary>
/// Reads configuration CSV/TSV files following the 2-header-row + comment-column standard:
///   - Row 0: Machine column names (optional leading '//' hide-row column)
///   - Row 1: Human-readable Vietnamese description / enum hints (skipped at runtime)
///   - Row 2+: Data rows (rows starting with '#' or '//' in column 0, or non-empty '//' column, are ignored)
/// Automatically detects UTF-8 (with/without BOM) and UTF-16 LE/BE, as well as comma (',') or tab ('\t') delimiters.
/// </summary>
public sealed class CsvTable
{
    public string FileName { get; }
    public IReadOnlyList<string> Headers { get; }
    public IReadOnlyDictionary<string, int> HeaderIndex { get; }
    public IReadOnlyList<CsvRow> Rows { get; }

    public CsvTable(
        string fileName,
        IReadOnlyList<string> headers,
        IReadOnlyDictionary<string, int> headerIndex,
        IReadOnlyList<CsvRow> rows)
    {
        FileName = fileName;
        Headers = headers;
        HeaderIndex = headerIndex;
        Rows = rows;
    }
}

public sealed class CsvRow
{
    private readonly string _fileName;
    private readonly IReadOnlyDictionary<string, int> _headerIndex;
    private readonly IReadOnlyList<string> _cells;

    public int LineNumber { get; }

    public CsvRow(
        string fileName,
        int lineNumber,
        IReadOnlyDictionary<string, int> headerIndex,
        IReadOnlyList<string> cells)
    {
        _fileName = fileName;
        LineNumber = lineNumber;
        _headerIndex = headerIndex;
        _cells = cells;
    }

    public bool HasColumn(string col) => _headerIndex.ContainsKey(col);

    public string GetString(string col, string defaultValue = "")
    {
        if (!_headerIndex.TryGetValue(col, out var idx) || idx < 0 || idx >= _cells.Count)
        {
            return defaultValue;
        }
        return _cells[idx].Trim();
    }

    public bool TryGetNonEmptyString(string col, out string value)
    {
        value = GetString(col);
        return !string.IsNullOrEmpty(value);
    }

    public int GetInt(string col, int defaultValue = 0)
    {
        var raw = GetString(col);
        if (string.IsNullOrEmpty(raw)) return defaultValue;
        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) return v;
        throw FormatErr(col, $"Expected integer, got '{raw}'.");
    }

    public int? GetNullableInt(string col)
    {
        var raw = GetString(col);
        if (string.IsNullOrEmpty(raw)) return null;
        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) return v;
        throw FormatErr(col, $"Expected integer or blank, got '{raw}'.");
    }

    public long GetLong(string col, long defaultValue = 0)
    {
        var raw = GetString(col);
        if (string.IsNullOrEmpty(raw)) return defaultValue;
        if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v)) return v;
        throw FormatErr(col, $"Expected long integer, got '{raw}'.");
    }

    public double GetDouble(string col, double defaultValue = 0.0)
    {
        var raw = GetString(col);
        if (string.IsNullOrEmpty(raw)) return defaultValue;
        if (double.TryParse(raw, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var v)) return v;
        throw FormatErr(col, $"Expected decimal number, got '{raw}'.");
    }

    public double? GetNullableDouble(string col)
    {
        var raw = GetString(col);
        if (string.IsNullOrEmpty(raw)) return null;
        if (double.TryParse(raw, NumberStyles.Float | NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var v)) return v;
        throw FormatErr(col, $"Expected decimal number or blank, got '{raw}'.");
    }

    public bool GetBool(string col, bool defaultValue = false)
    {
        var raw = GetString(col);
        if (string.IsNullOrEmpty(raw)) return defaultValue;
        if (raw is "1" || raw.Equals("true", StringComparison.OrdinalIgnoreCase) || raw.Equals("yes", StringComparison.OrdinalIgnoreCase))
            return true;
        if (raw is "0" || raw.Equals("false", StringComparison.OrdinalIgnoreCase) || raw.Equals("no", StringComparison.OrdinalIgnoreCase))
            return false;
        throw FormatErr(col, $"Expected bool (0/1/true/false), got '{raw}'.");
    }

    public TEnum GetEnum<TEnum>(string col, TEnum defaultValue = default) where TEnum : struct, Enum
    {
        var raw = GetString(col);
        if (string.IsNullOrEmpty(raw)) return defaultValue;

        if (typeof(TEnum) == typeof(AoInventoryPlace))
        {
            raw = raw.ToUpperInvariant() switch
            {
                "CON" => nameof(AoInventoryPlace.Container),
                "RCK" => nameof(AoInventoryPlace.Rucksack),
                "EQU" => nameof(AoInventoryPlace.Equipped),
                _ => raw
            };
        }
        else if (typeof(TEnum) == typeof(AoSpawnOverrideAction))
        {
            if (raw.Equals("REMOVE", StringComparison.OrdinalIgnoreCase) || raw.Equals("DELETE", StringComparison.OrdinalIgnoreCase))
            {
                raw = nameof(AoSpawnOverrideAction.Disable);
            }
        }

        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var intVal))
        {
            var obj = Enum.ToObject(typeof(TEnum), intVal);
            if (Enum.IsDefined(typeof(TEnum), obj))
            {
                return (TEnum)obj;
            }
            throw FormatErr(col, $"Integer code '{raw}' is not valid for enum {typeof(TEnum).Name}.");
        }

        if (Enum.TryParse<TEnum>(raw, ignoreCase: true, out var parsed) && Enum.IsDefined(typeof(TEnum), parsed))
        {
            return parsed;
        }

        throw FormatErr(col, $"Invalid value '{raw}' for enum {typeof(TEnum).Name}.");
    }

    public int[] GetIntArray(string col, char sep = '|')
    {
        var raw = GetString(col);
        if (string.IsNullOrEmpty(raw)) return [];
        var parts = raw.Split(sep, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var result = new int[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out result[i]))
            {
                throw FormatErr(col, $"Expected integer array separated by '{sep}', bad token '{parts[i]}' in '{raw}'.");
            }
        }
        return result;
    }

    public string[] GetStringArray(string col, char sep = '|')
    {
        var raw = GetString(col);
        if (string.IsNullOrEmpty(raw)) return [];
        return raw.Split(sep, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public (int Key, int Weight)[] GetWeightedPairs(string col)
    {
        var raw = GetString(col);
        if (string.IsNullOrEmpty(raw)) return [];
        var parts = raw.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var list = new (int Key, int Weight)[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            var kv = parts[i].Split('=');
            if (kv.Length != 2
                || !int.TryParse(kv[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var key)
                || !int.TryParse(kv[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var weight))
            {
                throw FormatErr(col, $"Expected 'key=weight|...' pair list, bad token '{parts[i]}' in '{raw}'.");
            }
            list[i] = (key, weight);
        }
        return list;
    }

    public (int Df, int Cnt, int Qty, int Trt)[] GetItemTuples(string col)
    {
        var raw = GetString(col);
        if (string.IsNullOrEmpty(raw)) return [];
        var parts = raw.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var list = new (int Df, int Cnt, int Qty, int Trt)[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            var seg = parts[i].Split('=');
            if (seg.Length is < 2 or > 4
                || !int.TryParse(seg[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var df)
                || !int.TryParse(seg[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var cnt))
            {
                throw FormatErr(col, $"Expected 'itemDF=cnt[=qty[=trt]]|...' list, bad token '{parts[i]}' in '{raw}'.");
            }
            var qty = 50;
            if (seg.Length >= 3 && !int.TryParse(seg[2].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out qty))
            {
                throw FormatErr(col, $"Invalid qty in item tuple '{parts[i]}'.");
            }
            var trt = 0;
            if (seg.Length >= 4 && !int.TryParse(seg[3].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out trt))
            {
                throw FormatErr(col, $"Invalid trait in item tuple '{parts[i]}'.");
            }
            list[i] = (df, cnt, qty, trt);
        }
        return list;
    }

    public (int Df, int Amt)[] GetWealthPairs(string col) => GetWeightedPairs(col);

    public FormatException FormatErr(string col, string detail) =>
        new($"[{_fileName}:{LineNumber}] column '{col}': {detail}");
}

public static class CsvTableReader
{
    public static CsvTable ReadTable(string path, bool hasSubheaderRow = true)
    {
        var fileName = Path.GetFileName(path);
        var text = ReadTextAutoEncoding(path);
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new FormatException($"[{fileName}:1] CSV file is empty.");
        }

        var delimiter = DetectDelimiter(text);
        var rawRows = ParseDelimitedRecords(text, delimiter, fileName);
        if (rawRows.Count == 0)
        {
            throw new FormatException($"[{fileName}:1] Missing header row.");
        }

        var (headerLineNo, headerCells) = rawRows[0];
        var headers = new List<string>(headerCells.Count);
        var headerIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < headerCells.Count; i++)
        {
            var h = headerCells[i].Trim();
            headers.Add(h);
            if (!string.IsNullOrEmpty(h) && !headerIndex.ContainsKey(h))
            {
                headerIndex[h] = i;
            }
        }

        if (headers.Count == 0 || headers.All(string.IsNullOrEmpty))
        {
            throw new FormatException($"[{fileName}:{headerLineNo}] Header row contains no column names.");
        }

        var hasCommentCol = string.Equals(headers[0], "//", StringComparison.Ordinal);
        var startRow = hasSubheaderRow && rawRows.Count > 1 ? 2 : 1;
        var dataRows = new List<CsvRow>(Math.Max(0, rawRows.Count - startRow));

        for (var r = startRow; r < rawRows.Count; r++)
        {
            var (lineNo, cells) = rawRows[r];
            if (cells.Count == 0 || cells.All(string.IsNullOrWhiteSpace))
            {
                continue;
            }

            var c0 = cells[0].Trim();
            if (c0.StartsWith("//", StringComparison.Ordinal) || c0.StartsWith('#'))
            {
                continue;
            }

            if (hasCommentCol && !string.IsNullOrWhiteSpace(c0))
            {
                // Non-empty cell in the leading '//' column disables/hides this config row
                continue;
            }

            // Skip rows whose data columns (excluding col 0 if col 0 is '//') are completely empty
            var checkStart = hasCommentCol ? 1 : 0;
            var anyValue = false;
            for (var c = checkStart; c < cells.Count; c++)
            {
                if (!string.IsNullOrWhiteSpace(cells[c]))
                {
                    anyValue = true;
                    break;
                }
            }
            if (!anyValue)
            {
                continue;
            }

            dataRows.Add(new CsvRow(fileName, lineNo, headerIndex, cells));
        }

        return new CsvTable(fileName, headers, headerIndex, dataRows);
    }

    private static string ReadTextAutoEncoding(string path)
    {
        // Use FileShare.ReadWrite so saving from Excel while reading has minimal contention
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var ms = new MemoryStream();
        fs.CopyTo(ms);
        var bytes = ms.ToArray();
        if (bytes.Length == 0) return string.Empty;

        Encoding enc;
        var bomOffset = 0;
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            enc = Encoding.Unicode; // UTF-16 LE
            bomOffset = 2;
        }
        else if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            enc = Encoding.BigEndianUnicode; // UTF-16 BE
            bomOffset = 2;
        }
        else if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            enc = Encoding.UTF8;
            bomOffset = 3;
        }
        else
        {
            enc = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);
        }

        return enc.GetString(bytes, bomOffset, bytes.Length - bomOffset);
    }

    private static char DetectDelimiter(string text)
    {
        var commas = 0;
        var tabs = 0;
        var inQuotes = false;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch == '"')
            {
                inQuotes = !inQuotes;
            }
            else if (!inQuotes)
            {
                if (ch == '\n' || ch == '\r') break;
                if (ch == ',') commas++;
                else if (ch == '\t') tabs++;
            }
        }
        return tabs > commas ? '\t' : ',';
    }

    private static List<(int LineNumber, List<string> Cells)> ParseDelimitedRecords(
        string text,
        char delimiter,
        string fileName)
    {
        var records = new List<(int LineNumber, List<string> Cells)>();
        var currentRow = new List<string>();
        var cell = new StringBuilder();
        var inQuotes = false;
        var lineNo = 1;
        var rowStartLine = 1;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        cell.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                }
                else
                {
                    if (ch == '\n') lineNo++;
                    cell.Append(ch);
                }
            }
            else
            {
                if (ch == '"')
                {
                    if (cell.Length == 0)
                    {
                        inQuotes = true;
                    }
                    else
                    {
                        cell.Append('"');
                    }
                }
                else if (ch == delimiter)
                {
                    currentRow.Add(cell.ToString());
                    cell.Clear();
                }
                else if (ch == '\r' || ch == '\n')
                {
                    if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    {
                        i++;
                    }
                    currentRow.Add(cell.ToString());
                    cell.Clear();
                    records.Add((rowStartLine, currentRow));
                    currentRow = [];
                    lineNo++;
                    rowStartLine = lineNo;
                }
                else
                {
                    cell.Append(ch);
                }
            }
        }

        if (inQuotes)
        {
            throw new FormatException($"[{fileName}:{rowStartLine}] Unterminated quoted field at end of file.");
        }

        if (cell.Length > 0 || currentRow.Count > 0)
        {
            currentRow.Add(cell.ToString());
            records.Add((rowStartLine, currentRow));
        }

        return records;
    }
}
