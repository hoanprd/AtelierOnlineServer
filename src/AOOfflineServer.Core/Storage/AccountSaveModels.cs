using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace AOOfflineServer.Core.Storage;

public sealed record PlayerAccount(
    long Id,
    string Code,
    string Guid,
    string Name,
    int Gender,
    int SessionId,
    int SessionCount,
    int Hair = 1,
    int HairColor = 1,
    int Skin = 1,
    int Face = 1,
    int Eye = 2,
    string Label = "",
    string CreatedAt = "",
    string UpdatedAt = "");

public sealed record PlayerAccountSummary(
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
    string UpdatedAt);

public sealed class AoAccountProfileSnapshot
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

public sealed class AoAccountSavePackage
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
    public AoAccountProfileSnapshot Account { get; set; } = new();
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
        AoAccountProfileSnapshot account,
        IReadOnlyList<int> completedTutorialDfs,
        JsonElement? state)
    {
        var sorted = completedTutorialDfs.OrderBy(x => x);
        var canonicalState = CanonicalizeState(state);
        var canonical = $"{format}|{schemaVersion}|{account.Code}|{account.Name}|{account.Gender}|{string.Join(",", sorted)}|{canonicalState}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    public static void Validate(AoAccountSavePackage pkg)
    {
        if (pkg is null) throw new InvalidOperationException("Dữ liệu save rỗng.");
        if (!IsSupportedFormat(pkg.Format))
            throw new InvalidOperationException($"Sai định dạng file save: '{pkg.Format}' (cần '{CurrentFormat}').");
        if (pkg.SchemaVersion != CurrentSchemaVersion)
            throw new InvalidOperationException($"Phiên bản schema không tương thích: {pkg.SchemaVersion}.");

        var profile = pkg.Account ?? new AoAccountProfileSnapshot();
        var tutos = (pkg.CompletedTutorialDfs ?? []).Distinct().OrderBy(x => x).ToList();
        if (!string.IsNullOrWhiteSpace(pkg.Sha256))
        {
            var expected = ComputeHash(pkg.Format, pkg.SchemaVersion, profile, tutos, pkg.State);
            if (!string.Equals(pkg.Sha256.Trim(), expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("File save bị hỏng hoặc đã bị chỉnh sửa (SHA-256 không khớp).");
        }
    }
}
