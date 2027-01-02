using AOOfflineServer.Core.GmContracts;
using AOOfflineServer.Game.Services;

namespace AOOfflineServer.Endpoints;

public static class AdminGmEndpoints
{
    public static void MapAdminGmEndpoints(WebApplication app, AoEndpointContext ctx, string listenUrl)
    {
        var gm = ctx.GmTool;
        var icons = ctx.GmIcons;
        var presence = ctx.GmPresence;

        var group = app.MapGroup("/admin/gm")
            .AddEndpointFilter(async (efCtx, next) =>
            {
                if (!AoEndpointContext.IsLoopbackRequest(efCtx.HttpContext))
                {
                    return AoEndpointContext.LoopbackForbidden();
                }
                return await next(efCtx);
            });

        // 1) Server overview
        group.MapGet("/overview", () => Results.Json(gm.GetOverview(listenUrl, ctx.CatchAllCount)));

        // 2) Live request feed (ring buffer 200)
        group.MapGet("/requests", (int? limit) => Results.Json(gm.GetRequests(limit ?? 100)));

        // 3) Bilingual MasterData catalog + /catalog/{kind} alias
        IResult HandleCatalog(string? kind, string? q, string? categ, int? limit, int? offset, bool? equipOnly, bool? gachaOnly, string? traitScope) =>
            Results.Json(gm.GetCatalog(kind ?? "all", q, categ, limit ?? 500, offset ?? 0, equipOnly, gachaOnly, traitScope));

        group.MapGet("/catalog", (string? kind, string? q, string? categ, int? limit, int? offset, bool? equipOnly, bool? gachaOnly, string? traitScope) =>
            HandleCatalog(kind, q, categ, limit, offset, equipOnly, gachaOnly, traitScope));
        group.MapGet("/catalog/{kind}", (string kind, string? q, string? categ, int? limit, int? offset, bool? equipOnly, bool? gachaOnly, string? traitScope) =>
            HandleCatalog(kind, q, categ, limit, offset, equipOnly, gachaOnly, traitScope));

        // 4) Icon pack PNG serving (server/gm/gm_icons.zip -> config/gm/gm_icons.zip)
        group.MapGet("/icons/{kind}/{id:int}.png", (string kind, int id, HttpResponse resp) =>
        {
            if (!icons.TryGetIconPng(kind, id, out var png))
            {
                return Results.NotFound(new { ok = false, error = $"Icon not found: {kind}/{id}.png" });
            }
            resp.Headers.CacheControl = "public, max-age=86400";
            return Results.Bytes(png, "image/png");
        });

        // 5) Accounts list (enriched with presence & save summary)
        group.MapGet("/accounts", () => Results.Json(gm.ListAccounts()));

        // 6) Read-only Account Inspector (Presence Purity: never touches LastSeenUtc or DB)
        group.MapGet("/accounts/{id:long}", (long id) =>
        {
            var detail = gm.GetAccountDetail(id);
            return detail is null
                ? Results.NotFound(new { ok = false, error = $"Account ID={id} not found." })
                : Results.Json(detail);
        });

        // 7) Send GM Present Box Mail (D3=P1, Pitfalls #24/#33, TRT guard)
        group.MapPost("/mail/send", async (HttpRequest req) =>
        {
            GmMailSendRequest? body;
            try { body = await req.ReadFromJsonAsync<GmMailSendRequest>(); }
            catch (System.Text.Json.JsonException) { return Results.BadRequest(new GmSimpleActionResponse { Ok = false, Error = "Invalid JSON payload." }); }

            var (ok, resBody) = gm.SendMail(body);
            if (ok)
            {
                ctx.Log($"\n[GM] Mail sent: mode={body?.TargetMode}, title='{body?.Title}', atts={body?.Attachments?.Count ?? 0}");
                return Results.Json(resBody);
            }
            return Results.BadRequest(resBody);
        });

        // 8) GM Mail history
        group.MapGet("/mail/history", (long? playerId, int? limit) =>
            Results.Json(gm.GetMailHistory(playerId ?? 0, limit ?? 100)));

        // 9) Withdraw unclaimed GM Mail (by playerId+presentId or batchId)
        group.MapPost("/mail/withdraw", async (HttpRequest req) =>
        {
            GmMailWithdrawRequest? body;
            try { body = await req.ReadFromJsonAsync<GmMailWithdrawRequest>(); }
            catch (System.Text.Json.JsonException) { return Results.BadRequest(new GmSimpleActionResponse { Ok = false, Error = "Invalid JSON payload." }); }

            var (ok, resBody) = gm.WithdrawMail(body);
            return ok ? Results.Json(resBody) : Results.BadRequest(resBody);
        });

        // 10) Events & Advent seasons snapshot
        group.MapGet("/events", () => Results.Json(gm.GetEvents()));

        // 11) Update event (runtime toggle or CSV persist with backup & rollback)
        group.MapPost("/events/update", async (HttpRequest req) =>
        {
            GmEventUpdateRequest? body;
            try { body = await req.ReadFromJsonAsync<GmEventUpdateRequest>(); }
            catch (System.Text.Json.JsonException) { return Results.BadRequest(new GmSimpleActionResponse { Ok = false, Error = "Invalid JSON payload." }); }

            var (ok, resBody) = gm.UpdateEvent(body);
            return ok ? Results.Json(resBody) : Results.BadRequest(resBody);
        });

        // 12) Switch active Advent season (0 = off, 1001..1019)
        group.MapPost("/events/advent", async (HttpRequest req) =>
        {
            GmEventAdventRequest? body;
            try { body = await req.ReadFromJsonAsync<GmEventAdventRequest>(); }
            catch { return Results.BadRequest(new GmSimpleActionResponse { Ok = false, Error = "Invalid JSON payload." }); }

            var (ok, resBody) = gm.SetAdventSeason(body);
            return ok ? Results.Json(resBody) : Results.BadRequest(resBody);
        });

        // 13) Reset runtime event overrides
        group.MapPost("/events/reset-overrides", () => Results.Json(gm.ResetEventOverrides()));

        // 14) Shop categories (12 fixed) & catalog items
        group.MapGet("/shop", () => Results.Json(gm.GetShop()));

        // 15) Create / update Shop item (qtExp=-1 -> blank CSV auto-compute)
        group.MapPost("/shop/save", async (HttpRequest req) =>
        {
            GmShopSaveRequest? body;
            try { body = await req.ReadFromJsonAsync<GmShopSaveRequest>(); }
            catch (System.Text.Json.JsonException) { return Results.BadRequest(new GmSimpleActionResponse { Ok = false, Error = "Invalid JSON payload." }); }

            var (ok, resBody) = gm.SaveShopItem(body);
            return ok ? Results.Json(resBody) : Results.BadRequest(resBody);
        });

        // 16) Delete Shop item
        group.MapPost("/shop/delete", async (HttpRequest req) =>
        {
            GmShopDeleteRequest? body;
            try { body = await req.ReadFromJsonAsync<GmShopDeleteRequest>(); }
            catch (System.Text.Json.JsonException) { return Results.BadRequest(new GmSimpleActionResponse { Ok = false, Error = "Invalid JSON payload." }); }

            var (ok, resBody) = gm.DeleteShopItem(body);
            return ok ? Results.Json(resBody) : Results.BadRequest(resBody);
        });

        // 17) Gacha banners, pools & servable banner list
        group.MapGet("/gacha", () => Results.Json(gm.GetGacha()));

        // 18) Save Gacha banner (protects 10000, blocks query string URLs)
        group.MapPost("/gacha/banner/save", async (HttpRequest req) =>
        {
            GmGachaBannerSaveRequest? body;
            try { body = await req.ReadFromJsonAsync<GmGachaBannerSaveRequest>(); }
            catch (System.Text.Json.JsonException) { return Results.BadRequest(new GmSimpleActionResponse { Ok = false, Error = "Invalid JSON payload." }); }

            var (ok, resBody) = gm.SaveGachaBanner(body);
            return ok ? Results.Json(resBody) : Results.BadRequest(resBody);
        });

        // 19) Delete Gacha banner (blocks 10000)
        group.MapPost("/gacha/banner/delete", async (HttpRequest req) =>
        {
            GmGachaBannerDeleteRequest? body;
            try { body = await req.ReadFromJsonAsync<GmGachaBannerDeleteRequest>(); }
            catch (System.Text.Json.JsonException) { return Results.BadRequest(new GmSimpleActionResponse { Ok = false, Error = "Invalid JSON payload." }); }

            var (ok, resBody) = gm.DeleteGachaBanner(body);
            return ok ? Results.Json(resBody) : Results.BadRequest(resBody);
        });

        // 20) Replace Gacha pool for 1 banner
        group.MapPost("/gacha/pool/save", async (HttpRequest req) =>
        {
            GmGachaPoolSaveRequest? body;
            try { body = await req.ReadFromJsonAsync<GmGachaPoolSaveRequest>(); }
            catch (System.Text.Json.JsonException) { return Results.BadRequest(new GmSimpleActionResponse { Ok = false, Error = "Invalid JSON payload." }); }

            var (ok, resBody) = gm.SaveGachaPool(body);
            return ok ? Results.Json(resBody) : Results.BadRequest(resBody);
        });

        // 21) List CSV backups
        group.MapGet("/backups", (string? table) => Results.Json(gm.GetBackups(table)));

        // 22) Restore CSV backup (blocks path traversal)
        group.MapPost("/backups/restore", async (HttpRequest req) =>
        {
            GmBackupRestoreRequest? body;
            try { body = await req.ReadFromJsonAsync<GmBackupRestoreRequest>(); }
            catch (System.Text.Json.JsonException) { return Results.BadRequest(new GmSimpleActionResponse { Ok = false, Error = "Invalid JSON payload." }); }

            var (ok, resBody) = gm.RestoreBackup(body);
            return ok ? Results.Json(resBody) : Results.BadRequest(resBody);
        });

        _ = presence;
    }
}
