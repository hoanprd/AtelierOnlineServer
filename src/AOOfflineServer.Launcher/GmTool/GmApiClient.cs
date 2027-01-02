using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AOOfflineServer.Core.GmContracts;

namespace AOOfflineServer.Launcher.GmTool;

public sealed class GmApiException(string message, HttpStatusCode? statusCode = null, bool isOffline = false)
    : Exception(message)
{
    public HttpStatusCode? StatusCode { get; } = statusCode;
    public bool IsOffline { get; } = isOffline;
}

/// <summary>
/// Async loopback-only HTTP client targeting http://127.0.0.1:&lt;port&gt;/admin/gm/*.
/// </summary>
public sealed class GmApiClient : IDisposable
{
    private static readonly JsonSerializerOptions JsonOpts = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _http;
    private readonly Func<int> _getPort;

    public string BaseUrl => $"http://127.0.0.1:{Math.Clamp(_getPort(), 1, 65535)}";

    public GmApiClient(Func<int> getPort)
    {
        _getPort = getPort;
        _http = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(12)
        };
    }

    public Task<GmOverviewResponse> GetOverviewAsync(CancellationToken ct = default) =>
        GetAsync<GmOverviewResponse>("/admin/gm/overview", ct);

    public Task<GmRequestsResponse> GetRequestsAsync(int limit = 120, CancellationToken ct = default) =>
        GetAsync<GmRequestsResponse>($"/admin/gm/requests?limit={Math.Clamp(limit, 1, 200)}", ct);

    public Task<GmCatalogResponse> GetCatalogAsync(string kind = "all", string? query = null, string? categ = null, int limit = 2000, int offset = 0, CancellationToken ct = default)
    {
        var qs = new List<string> { $"kind={Uri.EscapeDataString(kind)}", $"limit={limit}", $"offset={offset}" };
        if (!string.IsNullOrWhiteSpace(query)) qs.Add($"q={Uri.EscapeDataString(query)}");
        if (!string.IsNullOrWhiteSpace(categ)) qs.Add($"categ={Uri.EscapeDataString(categ)}");
        return GetAsync<GmCatalogResponse>("/admin/gm/catalog?" + string.Join("&", qs), ct);
    }

    public Task<GmAccountsResponse> GetAccountsAsync(CancellationToken ct = default) =>
        GetAsync<GmAccountsResponse>("/admin/gm/accounts", ct);

    public Task<GmAccountDetailResponse> GetAccountDetailAsync(long id, CancellationToken ct = default) =>
        GetAsync<GmAccountDetailResponse>($"/admin/gm/accounts/{id}", ct);

    public Task<GmMailSendResponse> SendMailAsync(GmMailSendRequest req, CancellationToken ct = default) =>
        PostAsync<GmMailSendRequest, GmMailSendResponse>("/admin/gm/mail/send", req, ct);

    public Task<GmMailHistoryResponse> GetMailHistoryAsync(long playerId = 0, int limit = 120, CancellationToken ct = default) =>
        GetAsync<GmMailHistoryResponse>($"/admin/gm/mail/history?playerId={playerId}&limit={Math.Clamp(limit, 1, 200)}", ct);

    public Task<GmMailWithdrawResponse> WithdrawMailAsync(GmMailWithdrawRequest req, CancellationToken ct = default) =>
        PostAsync<GmMailWithdrawRequest, GmMailWithdrawResponse>("/admin/gm/mail/withdraw", req, ct);

    public Task<GmEventsResponse> GetEventsAsync(CancellationToken ct = default) =>
        GetAsync<GmEventsResponse>("/admin/gm/events", ct);

    public Task<GmSimpleActionResponse> UpdateEventAsync(GmEventUpdateRequest req, CancellationToken ct = default) =>
        PostAsync<GmEventUpdateRequest, GmSimpleActionResponse>("/admin/gm/events/update", req, ct);

    public Task<GmSimpleActionResponse> SetAdventEventAsync(GmEventAdventRequest req, CancellationToken ct = default) =>
        PostAsync<GmEventAdventRequest, GmSimpleActionResponse>("/admin/gm/events/advent", req, ct);

    public Task<GmSimpleActionResponse> ResetEventOverridesAsync(CancellationToken ct = default) =>
        PostAsync<object, GmSimpleActionResponse>("/admin/gm/events/reset-overrides", new { }, ct);

    public Task<GmShopResponse> GetShopAsync(CancellationToken ct = default) =>
        GetAsync<GmShopResponse>("/admin/gm/shop", ct);

    public Task<GmSimpleActionResponse> SaveShopItemAsync(GmShopSaveRequest req, CancellationToken ct = default) =>
        PostAsync<GmShopSaveRequest, GmSimpleActionResponse>("/admin/gm/shop/save", req, ct);

    public Task<GmSimpleActionResponse> DeleteShopItemAsync(int shopDf, CancellationToken ct = default) =>
        PostAsync<GmShopDeleteRequest, GmSimpleActionResponse>("/admin/gm/shop/delete", new GmShopDeleteRequest { ShopDf = shopDf }, ct);

    public Task<GmGachaResponse> GetGachaAsync(CancellationToken ct = default) =>
        GetAsync<GmGachaResponse>("/admin/gm/gacha", ct);

    public Task<GmSimpleActionResponse> SaveGachaBannerAsync(GmGachaBannerSaveRequest req, CancellationToken ct = default) =>
        PostAsync<GmGachaBannerSaveRequest, GmSimpleActionResponse>("/admin/gm/gacha/banner/save", req, ct);

    public Task<GmSimpleActionResponse> DeleteGachaBannerAsync(int gachaDf, bool deletePool, CancellationToken ct = default) =>
        PostAsync<GmGachaBannerDeleteRequest, GmSimpleActionResponse>("/admin/gm/gacha/banner/delete", new GmGachaBannerDeleteRequest { GachaDf = gachaDf, DeletePool = deletePool }, ct);

    public Task<GmSimpleActionResponse> SaveGachaPoolAsync(GmGachaPoolSaveRequest req, CancellationToken ct = default) =>
        PostAsync<GmGachaPoolSaveRequest, GmSimpleActionResponse>("/admin/gm/gacha/pool/save", req, ct);

    public Task<GmBackupsResponse> GetBackupsAsync(string? table = null, CancellationToken ct = default)
    {
        var path = string.IsNullOrWhiteSpace(table)
            ? "/admin/gm/backups"
            : $"/admin/gm/backups?table={Uri.EscapeDataString(table)}";
        return GetAsync<GmBackupsResponse>(path, ct);
    }

    public Task<GmBackupRestoreResponse> RestoreBackupAsync(string fileName, CancellationToken ct = default) =>
        PostAsync<GmBackupRestoreRequest, GmBackupRestoreResponse>("/admin/gm/backups/restore", new GmBackupRestoreRequest { FileName = fileName }, ct);

    // Basic account management delegates cleanly to existing loopback /admin/accounts/* routes.
    public Task<GmSimpleActionResponse> SelectAccountAsync(long id, CancellationToken ct = default) =>
        PostAsync<object, GmSimpleActionResponse>("/admin/accounts/select", new { id }, ct);

    public Task<GmSimpleActionResponse> RenameAccountAsync(long id, string label, CancellationToken ct = default) =>
        PostAsync<object, GmSimpleActionResponse>("/admin/accounts/rename", new { id, label }, ct);

    public Task<GmSimpleActionResponse> ResetAccountAsync(long id, CancellationToken ct = default) =>
        PostAsync<object, GmSimpleActionResponse>("/admin/accounts/reset", new { id }, ct);

    public async Task<byte[]?> TryGetBytesAsync(string pathOrAbsoluteUrl, CancellationToken ct = default)
    {
        try
        {
            var url = pathOrAbsoluteUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || pathOrAbsoluteUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                ? pathOrAbsoluteUrl
                : BaseUrl + (pathOrAbsoluteUrl.StartsWith('/') ? pathOrAbsoluteUrl : "/" + pathOrAbsoluteUrl);
            using var resp = await _http.GetAsync(url, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            return await resp.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            return null;
        }
    }

    private async Task<T> GetAsync<T>(string path, CancellationToken ct)
    {
        try
        {
            using var resp = await _http.GetAsync(BaseUrl + path, ct).ConfigureAwait(false);
            return await ReadJsonOrThrowAsync<T>(resp, ct).ConfigureAwait(false);
        }
        catch (GmApiException) { throw; }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (HttpRequestException ex)
        {
            throw new GmApiException($"Server unreachable at {BaseUrl}: {ex.Message}", isOffline: true);
        }
        catch (TaskCanceledException)
        {
            throw new GmApiException($"Request timed out connecting to {BaseUrl}.", isOffline: true);
        }
    }

    private async Task<TResp> PostAsync<TReq, TResp>(string path, TReq body, CancellationToken ct)
    {
        try
        {
            using var content = new StringContent(JsonSerializer.Serialize(body, JsonOpts), Encoding.UTF8, "application/json");
            using var resp = await _http.PostAsync(BaseUrl + path, content, ct).ConfigureAwait(false);
            return await ReadJsonOrThrowAsync<TResp>(resp, ct).ConfigureAwait(false);
        }
        catch (GmApiException) { throw; }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (HttpRequestException ex)
        {
            throw new GmApiException($"Server unreachable at {BaseUrl}: {ex.Message}", isOffline: true);
        }
        catch (TaskCanceledException)
        {
            throw new GmApiException($"Request timed out connecting to {BaseUrl}.", isOffline: true);
        }
    }

    private static async Task<T> ReadJsonOrThrowAsync<T>(HttpResponseMessage resp, CancellationToken ct)
    {
        var raw = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
        {
            var errMsg = ExtractErrorMessage(raw);
            if (resp.StatusCode == HttpStatusCode.Forbidden)
                throw new GmApiException(errMsg ?? "Access denied (403): Admin/GM endpoints are loopback-only (127.0.0.1).", resp.StatusCode);
            if (resp.StatusCode == HttpStatusCode.BadRequest)
                throw new GmApiException(errMsg ?? "Validation failed (400).", resp.StatusCode);
            throw new GmApiException(errMsg ?? $"HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}", resp.StatusCode);
        }

        if (string.IsNullOrWhiteSpace(raw))
            throw new GmApiException("Server returned an empty response.", resp.StatusCode);

        try
        {
            var parsed = JsonSerializer.Deserialize<T>(raw, JsonOpts);
            return parsed ?? throw new GmApiException("Failed to parse server JSON response.", resp.StatusCode);
        }
        catch (JsonException ex)
        {
            throw new GmApiException($"Malformed JSON from server: {ex.Message}", resp.StatusCode);
        }
    }

    private static string? ExtractErrorMessage(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        try
        {
            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind == JsonValueKind.Object)
            {
                if (doc.RootElement.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.String)
                    return err.GetString();
                if (doc.RootElement.TryGetProperty("message", out var msg) && msg.ValueKind == JsonValueKind.String)
                    return msg.GetString();
            }
        }
        catch { /* fallback to raw snippet */ }
        return raw.Length > 200 ? raw[..200] : raw;
    }

    public void Dispose() => _http.Dispose();
}
