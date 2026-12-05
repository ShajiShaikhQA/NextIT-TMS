using System.Net;
using System.Text;
using NextIT.Middleware.Infrastructure.Devices;
using NextIT.Middleware.Infrastructure.Setup;

namespace NextIT.Middleware.Gateway.Endpoints;

/// <summary>
/// ZKTeco Push (ADMS) endpoints that real ZKTeco terminals and the NextIT simulator call.
/// The device-side setting is "Cloud server / ADMS": server address = this PC, port 7081 (Gateway appsettings.json, Kestrel URL).
/// </summary>
public static class ZkPushEndpoints
{
    private const int MaxPhotoBytes = 10 * 1024 * 1024;

    public static void MapZkPush(this WebApplication app)
    {
        var g = app.MapGroup("/iclock");

        // Handshake: the device introduces itself and receives its options.
        g.MapGet("/cdata", (HttpContext ctx, CancellationToken ct) => Handle(ctx, async (svc, c) =>
        {
            var options = await svc.HandshakeAsync(c, ct);
            return options is null ? Blocked() : Text(options);
        }, ct));

        // Data upload: ATTLOG (punches), OPERLOG (users, fingerprints) and other tables.
        g.MapPost("/cdata", (HttpContext ctx, CancellationToken ct) => Handle(ctx, async (svc, c) =>
        {
            var body = await ReadTextAsync(ctx.Request, ct);
            var n = await svc.ReceiveTableAsync(c, ctx.Request.Query["table"], ctx.Request.Query["Stamp"], body, ct);
            return n is null ? Blocked() : Text($"OK: {n}");
        }, ct));

        // Photo upload (ATTPHOTO): text header, \0, JPEG bytes.
        g.MapPost("/fdata", (HttpContext ctx, CancellationToken ct) => Handle(ctx, async (svc, c) =>
        {
            if (ctx.Request.ContentLength > MaxPhotoBytes) return Results.Text("Too large", statusCode: 413);
            using var ms = new MemoryStream();
            await ctx.Request.Body.CopyToAsync(ms, ct);
            return await svc.ReceivePhotoAsync(c, ms.ToArray(), ct) ? Text("OK") : Blocked();
        }, ct));

        // Heartbeat: "OK", or commands waiting for the device.
        g.MapGet("/getrequest", (HttpContext ctx, CancellationToken ct) => Handle(ctx, async (svc, c) =>
        {
            var answer = await svc.HeartbeatAsync(c, ctx.Request.Query["INFO"], ct);
            return answer is null ? Blocked() : Text(answer);
        }, ct));

        // Command results.
        g.MapPost("/devicecmd", (HttpContext ctx, CancellationToken ct) => Handle(ctx, async (svc, c) =>
        {
            var n = await svc.CommandRepliesAsync(c, await ReadTextAsync(ctx.Request, ct), ct);
            return n is null ? Blocked() : Text("OK");
        }, ct));

        g.MapGet("/ping", () => Text("OK"));
    }

    private static async Task<IResult> Handle(HttpContext ctx, Func<DeviceIngestService, DeviceContact, Task<IResult>> action, CancellationToken ct)
    {
        string serial = ctx.Request.Query["SN"].ToString().Trim();
        if (serial.Length is 0 or > 64) return Results.Text("SN missing", statusCode: 400);

        // Until the Setup wizard has created the database, devices are asked to retry later.
        var readiness = ctx.RequestServices.GetRequiredService<GatewayReadiness>();
        if (!await readiness.IsReadyAsync(ct)) return Results.Text("NextIT Bridge is not set up yet", statusCode: 503);

        var svc = ctx.RequestServices.GetRequiredService<DeviceIngestService>();
        var contact = new DeviceContact(serial, ClientIp(ctx), ctx.Request.Query["pushver"].ToString() is { Length: > 0 } v ? v : null);
        return await action(svc, contact);
    }

    private static string? ClientIp(HttpContext ctx)
    {
        var ip = ctx.Connection.RemoteIpAddress;
        if (ip is null) return null;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        return IPAddress.IsLoopback(ip) ? "127.0.0.1" : ip.ToString();
    }

    private static async Task<string> ReadTextAsync(HttpRequest request, CancellationToken ct)
    {
        using var reader = new StreamReader(request.Body, Encoding.UTF8);
        return await reader.ReadToEndAsync(ct);
    }

    private static IResult Text(string body) => Results.Text(body, "text/plain", Encoding.UTF8);

    private static IResult Blocked() => Results.Text("Device blocked", statusCode: 403);
}

/// <summary>Caches whether the database is ready, so device requests do not check migrations every time.</summary>
public sealed class GatewayReadiness(DatabaseSetupService setup)
{
    private bool _ready;
    private DateTime _checkedUtc = DateTime.MinValue;

    public async Task<bool> IsReadyAsync(CancellationToken ct)
    {
        var age = DateTime.UtcNow - _checkedUtc;
        if ((_ready && age < TimeSpan.FromSeconds(60)) || (!_ready && age < TimeSpan.FromSeconds(5))) return _ready;
        _ready = await setup.IsDatabaseReadyAsync(ct);
        _checkedUtc = DateTime.UtcNow;
        return _ready;
    }
}
