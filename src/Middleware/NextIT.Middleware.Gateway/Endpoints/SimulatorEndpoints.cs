using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Infrastructure.Persistence;
using NextIT.Middleware.Infrastructure.Simulator;

namespace NextIT.Middleware.Gateway.Endpoints;

/// <summary>
/// Simulator API: the NextIT simulator (a browser app) loads and saves its devices, people, punch memory
/// and settings here instead of in the browser. On when "Simulator.Enabled" is true in Bridge settings
/// (Settings → Simulator); without a value it is on for development PCs and off elsewhere.
/// </summary>
public static class SimulatorEndpoints
{
    public static void MapSimulatorApi(this WebApplication app)
    {
        var g = app.MapGroup("/sim/api");

        g.MapGet("/ping", (HttpContext ctx, CancellationToken ct) => Guard(ctx, ct, _ => Task.FromResult(Results.Json(new
        {
            service = "NextIT Bridge Simulator API",
            version = typeof(SimulatorEndpoints).Assembly.GetName().Version?.ToString(3)
        }))));

        g.MapGet("/state", (HttpContext ctx, CancellationToken ct) => Guard(ctx, ct, async store =>
        {
            var s = await store.LoadAsync(ct);
            return Results.Json(new { devices = s.Devices, people = s.People, attempts = s.Attempts, settings = s.Settings });
        }));

        g.MapPost("/{collection}/sync", (string collection, SimSyncRequest req, HttpContext ctx, CancellationToken ct) => Guard(ctx, ct, async store =>
        {
            var r = await store.SyncAsync(collection, req, ct);
            return r is { } x ? Results.Json(new { upserted = x.Upserted, deleted = x.Deleted }) : Results.NotFound(new { error = $"Unknown collection '{collection}'" });
        }));

        // Photos for new simulator users, from the folder set in Settings → Simulator. Only names are listed; files are served one by one.
        g.MapGet("/photos", (HttpContext ctx, CancellationToken ct) => Guard(ctx, ct, async _ =>
        {
            var folder = await PhotoFolderAsync(ctx, ct);
            return Results.Json(new { configured = folder is not null, files = SimulatorPhotos.List(folder) });
        }));

        g.MapGet("/photos/{name}", (string name, HttpContext ctx, CancellationToken ct) => Guard(ctx, ct, async _ =>
        {
            var photo = SimulatorPhotos.Find(await PhotoFolderAsync(ctx, ct), name);
            return photo is { } p ? Results.File(p.Path, p.ContentType) : Results.NotFound(new { error = "Photo not found" });
        }));

        g.MapPut("/settings/{key}", (string key, JsonElement value, HttpContext ctx, CancellationToken ct) => Guard(ctx, ct, async store =>
        {
            if (!SimulatorStore.SettingKeys.Contains(key)) return Results.NotFound(new { error = $"Unknown setting '{key}'" });
            await store.SaveSettingAsync(key, value, ct);
            return Results.Json(new { saved = key });
        }));
    }

    private static Task<string?> PhotoFolderAsync(HttpContext ctx, CancellationToken ct) =>
        ctx.RequestServices.GetRequiredService<MiddlewareDbContext>().AppSettings.AsNoTracking()
            .Where(x => x.Key == SimulatorPhotos.FolderSetting).Select(x => x.Value).FirstOrDefaultAsync(ct);

    /// <summary>Checks that Bridge is set up and the Simulator API is switched on, then runs the action.</summary>
    private static async Task<IResult> Guard(HttpContext ctx, CancellationToken ct, Func<SimulatorStore, Task<IResult>> action)
    {
        var services = ctx.RequestServices;
        if (!await services.GetRequiredService<GatewayReadiness>().IsReadyAsync(ct))
            return Results.Json(new { error = "NextIT Bridge is not set up yet. Finish the Setup wizard in the Bridge admin site." }, statusCode: 503);

        var db = services.GetRequiredService<MiddlewareDbContext>();
        var value = await db.AppSettings.AsNoTracking().Where(x => x.Key == SimulatorStore.EnabledSetting).Select(x => x.Value).FirstOrDefaultAsync(ct);
        var enabled = bool.TryParse(value, out var on) ? on : services.GetRequiredService<IWebHostEnvironment>().IsDevelopment();
        if (!enabled)
            return Results.Json(new { error = "The Simulator API is switched off. An Admin can switch it on in NextIT Bridge under Settings → Simulator." }, statusCode: 403);

        return await action(services.GetRequiredService<SimulatorStore>());
    }
}
