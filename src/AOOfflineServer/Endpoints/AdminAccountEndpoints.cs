using AOOfflineServer.Core.Storage;

namespace AOOfflineServer.Endpoints;

public static class AdminAccountEndpoints
{
    public static void MapAdminAccountEndpoints(WebApplication app, AoEndpointContext ctx)
    {
        var db = ctx.Db;
        var stateSvc = ctx.StateSvc;

        var accountsGroup = app.MapGroup("/admin/accounts")
            .AddEndpointFilter(async (efCtx, next) =>
            {
                if (!AoEndpointContext.IsLoopbackRequest(efCtx.HttpContext))
                {
                    return AoEndpointContext.LoopbackForbidden();
                }
                return await next(efCtx);
            });

        accountsGroup.MapGet("", () => Results.Json(new
        {
            ok = true,
            activeAccountId = db.GetActivePlayerId(),
            accounts = db.ListAccounts()
        }));

        accountsGroup.MapPost("/create", async (HttpRequest req) =>
        {
            var body = await req.ReadFromJsonAsync<AdminCreateAccountRequest>();
            var acc = db.CreateAccount(body?.Label, body?.Name, body?.SetActive ?? true);
            ctx.Log($"\n[ADMIN] Created account ID={acc.Id}, Label='{acc.Label}', Code={acc.Code}, Active={body?.SetActive ?? true}");
            return Results.Json(new
            {
                ok = true,
                activeAccountId = db.GetActivePlayerId(),
                account = acc,
                accounts = db.ListAccounts()
            });
        });

        accountsGroup.MapPost("/select", async (HttpRequest req) =>
        {
            var body = await req.ReadFromJsonAsync<AdminAccountIdRequest>();
            if (body is null || body.Id < 0)
                return Results.BadRequest(new { ok = false, message = "id (>=0) is required." });

            try
            {
                db.SetActivePlayerId(body.Id);
                ctx.Log($"\n[ADMIN] Selected active account ID={body.Id}");
                return Results.Json(new
                {
                    ok = true,
                    activeAccountId = db.GetActivePlayerId(),
                    accounts = db.ListAccounts()
                });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { ok = false, message = ex.Message });
            }
        });

        accountsGroup.MapPost("/rename", async (HttpRequest req) =>
        {
            var body = await req.ReadFromJsonAsync<AdminRenameAccountRequest>();
            if (body is null || body.Id <= 0)
                return Results.BadRequest(new { ok = false, message = "id (>0) is required." });

            var ok = db.RenameAccountLabel(body.Id, body.Label ?? string.Empty);
            if (!ok) return Results.NotFound(new { ok = false, message = $"Account ID={body.Id} not found." });
            return Results.Json(new { ok = true, accounts = db.ListAccounts() });
        });

        accountsGroup.MapPost("/reset", async (HttpRequest req) =>
        {
            var body = await req.ReadFromJsonAsync<AdminAccountIdRequest>();
            if (body is null || body.Id <= 0)
                return Results.BadRequest(new { ok = false, message = "id (>0) is required." });

            if (db.GetById(body.Id) is null)
                return Results.NotFound(new { ok = false, message = $"Account ID={body.Id} not found." });

            db.ResetPlayer(body.Id);
            stateSvc.EvictPlayerState(body.Id);
            ctx.GmPresence.RemovePlayerPresence(body.Id);
            ctx.Log($"\n[ADMIN] Reset account ID={body.Id} and evicted state cache.");
            return Results.Json(new { ok = true, activeAccountId = db.GetActivePlayerId(), accounts = db.ListAccounts() });
        });

        accountsGroup.MapPost("/delete", async (HttpRequest req) =>
        {
            var body = await req.ReadFromJsonAsync<AdminAccountIdRequest>();
            if (body is null || body.Id <= 0)
                return Results.BadRequest(new { ok = false, message = "id (>0) is required." });

            var ok = db.DeleteAccount(body.Id);
            if (!ok) return Results.NotFound(new { ok = false, message = $"Account ID={body.Id} not found." });
            stateSvc.EvictPlayerState(body.Id);
            ctx.GmPresence.RemovePlayerPresence(body.Id);
            ctx.Log($"\n[ADMIN] Deleted account ID={body.Id} and evicted state cache.");
            return Results.Json(new { ok = true, activeAccountId = db.GetActivePlayerId(), accounts = db.ListAccounts() });
        });

        accountsGroup.MapGet("/{id:long}/export", (long id) =>
        {
            var pkg = db.ExportAccountSave(id);
            if (pkg is null)
                return Results.NotFound(new { ok = false, message = $"Account ID={id} not found." });
            return Results.Json(pkg);
        });

        accountsGroup.MapPost("/import", async (HttpRequest req) =>
        {
            var body = await req.ReadFromJsonAsync<AdminImportAccountRequest>();
            if (body?.Package is null)
                return Results.BadRequest(new { ok = false, message = "package is required." });

            try
            {
                var acc = db.ImportAccountSave(body.Package, body.SetActive ?? true, body.OverwritePlayerId ?? 0);
                stateSvc.EvictPlayerState(acc.Id);
                ctx.Log($"\n[ADMIN] Imported account ID={acc.Id}, Label='{acc.Label}', Name='{acc.Name}', Overwrite={body.OverwritePlayerId ?? 0}");
                return Results.Json(new
                {
                    ok = true,
                    activeAccountId = db.GetActivePlayerId(),
                    account = acc,
                    accounts = db.ListAccounts()
                });
            }
            catch (Exception ex)
            {
                return Results.BadRequest(new { ok = false, message = ex.Message });
            }
        });

        app.MapPost("/admin/shutdown", (HttpContext httpCtx, IHostApplicationLifetime lifetime) =>
        {
            if (!AoEndpointContext.IsLoopbackRequest(httpCtx))
            {
                return AoEndpointContext.LoopbackForbidden();
            }

            ctx.Log("\n[ADMIN] Graceful shutdown requested via /admin/shutdown.");
            _ = Task.Run(async () =>
            {
                await Task.Delay(50).ConfigureAwait(false);
                lifetime.StopApplication();
            });
            return Results.Json(new { ok = true, message = "Shutting down..." });
        });
    }

    private sealed record AdminCreateAccountRequest(string? Label, string? Name, bool? SetActive);
    private sealed record AdminAccountIdRequest(long Id);
    private sealed record AdminRenameAccountRequest(long Id, string? Label);
    private sealed record AdminImportAccountRequest(AoAccountSavePackage? Package, bool? SetActive, long? OverwritePlayerId);
}
