using System.Net;
using NextIT.Middleware.Infrastructure.Setup;

namespace NextIT.Middleware.Web.Infrastructure;

/// <summary>
/// Sends every request to the Setup wizard until the database and an admin account exist.
/// While setup is incomplete it is only allowed from the server itself, so nobody on the
/// network can take over a fresh installation.
/// </summary>
public sealed class SetupGateMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext ctx, SetupState state)
    {
        var path = ctx.Request.Path;
        if (path.StartsWithSegments("/health") || path.StartsWithSegments("/theme") || path.StartsWithSegments("/css")
            || path.StartsWithSegments("/js") || path.StartsWithSegments("/img") || path.StartsWithSegments("/favicon.ico")
            || path.StartsWithSegments("/language"))
        {
            await next(ctx);
            return;
        }

        var stage = await state.GetAsync(ctx.RequestAborted);
        if (stage == SetupStage.Complete)
        {
            // Setup pages are closed once done; database changes go through Configuration → Database (admins only).
            if (path.StartsWithSegments("/setup"))
            {
                ctx.Response.Redirect("/");
                return;
            }
            await next(ctx);
            return;
        }

        if (!IsLocal(ctx))
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            await ctx.Response.WriteAsync("NextIT Bridge is not set up yet. Open it on the server itself (https://localhost) to run the Setup wizard.");
            return;
        }

        if (!path.StartsWithSegments("/setup"))
        {
            ctx.Response.Redirect("/setup");
            return;
        }

        await next(ctx);
    }

    private static bool IsLocal(HttpContext ctx)
    {
        var remote = ctx.Connection.RemoteIpAddress;
        if (remote is null) return true; // in-process / test server
        if (IPAddress.IsLoopback(remote)) return true;
        return remote.Equals(ctx.Connection.LocalIpAddress);
    }
}
