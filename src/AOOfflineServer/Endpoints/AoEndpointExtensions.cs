using AOOfflineServer.Core.Storage;
using AOOfflineServer.Protocol;

namespace AOOfflineServer.Endpoints;

public sealed record AoRequestContext(
    HttpRequest Http,
    PlayerAccount Account,
    int SessionCount,
    Dictionary<string, byte[]> Parts);

public sealed record AoRequestContext<TReq>(
    HttpRequest Http,
    PlayerAccount Account,
    int SessionCount,
    TReq? Req,
    Dictionary<string, byte[]> Parts) where TReq : class;

/// <summary>
/// Template Method pipeline helpers eliminating repeated multipart/MessagePack/session/envelope
/// boilerplate across endpoint modules while preserving exact OG JP v3.15.3 wire format.
/// </summary>
public static class AoEndpointExtensions
{
    public static void PopulateEnvelope(this ResponseDataCommon resp, AoEndpointContext ctx, PlayerAccount acc, int scnt, int err = 0, List<PopupInfoData>? pop = null)
    {
        resp.ERR = err;
        if (pop is not null) resp.POP = pop;
        resp.SVR = new ServerInfoData { MODE = 0, TIME = AoEndpointContext.NowJst() };
        resp.SES = new SessionData { ID = (int)acc.Id, CNT = scnt, CV = ctx.ClientVersion };
        resp.USER = AoEndpointContext.ToUserInfo(acc);
    }

    public static IResult Ok<TResp>(this AoEndpointContext ctx, PlayerAccount acc, int scnt, Action<TResp>? configure = null)
        where TResp : ResponseDataCommon, new()
    {
        var resp = new TResp();
        resp.PopulateEnvelope(ctx, acc, scnt);
        configure?.Invoke(resp);
        return AoEndpointContext.MsgPackResult(resp);
    }

    public static IResult Error<TResp>(this AoEndpointContext ctx, PlayerAccount acc, int scnt, int err, List<PopupInfoData>? pop = null, Action<TResp>? configure = null)
        where TResp : ResponseDataCommon, new()
    {
        var resp = new TResp();
        resp.PopulateEnvelope(ctx, acc, scnt, err, pop);
        configure?.Invoke(resp);
        return AoEndpointContext.MsgPackResult(resp);
    }

    public static RouteHandlerBuilder MapAoPost(
        this AoEndpointContext ctx,
        WebApplication app,
        string route,
        Func<AoRequestContext, IResult> handler)
    {
        return app.MapPost(route, async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, _, parts) = await ctx.ParseAoRequestAsync(req);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = ctx.Db.BumpSession(account.Id);
            return handler(new AoRequestContext(req, account, scnt, parts));
        });
    }

    public static RouteHandlerBuilder MapAoPost<TReq>(
        this AoEndpointContext ctx,
        WebApplication app,
        string route,
        Func<AoRequestContext<TReq>, IResult> handler)
        where TReq : class
    {
        return app.MapPost(route, async (HttpRequest req) =>
        {
            ctx.Log($"\n[API] POST {req.Path}");
            var (sesBytes, reqBytes, parts) = await ctx.ParseAoRequestAsync(req);
            var parsed = AoEndpointContext.TryDeserialize<TReq>(reqBytes);
            var account = ctx.ResolveAccount(sesBytes);
            var (_, scnt) = ctx.Db.BumpSession(account.Id);
            return handler(new AoRequestContext<TReq>(req, account, scnt, parsed, parts));
        });
    }
}
