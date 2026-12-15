using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Core.Configuration;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Persistence;
using NextIT.Middleware.Infrastructure.Security;
using NextIT.Middleware.Infrastructure.Simulator;

namespace NextIT.Middleware.Web.Controllers;

public sealed record SimulatorSettingsViewModel(bool Enabled, bool IsDefault, int Devices, int People, int Attempts, DateTime? LastChangeUtc, string GatewayUrl);

/// <summary>Settings → Simulator: switch the Simulator API on or off and see or clear the simulator's data (SIM_ tables).</summary>
[Authorize(Policy = "Admin")]
[Route("configuration/simulator")]
public sealed class SimulatorSettingsController(MiddlewareDbContext db, SimulatorStore store, IWebHostEnvironment env, IConfiguration config, AuditService audit) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var value = await db.AppSettings.AsNoTracking().Where(x => x.Key == SimulatorStore.EnabledSetting).Select(x => x.Value).FirstOrDefaultAsync(ct);
        var (devices, people, attempts, last) = await store.CountsAsync(ct);
        var gateway = GatewaySettings.Load(BridgeHome.Path) is { } gw ? $"http://localhost:{gw.Port}" : config["Middleware:GatewayUrl"] ?? "";
        return View(new SimulatorSettingsViewModel(
            bool.TryParse(value, out var on) ? on : env.IsDevelopment(), value is null, devices, people, attempts, last, gateway));
    }

    [HttpPost("enabled")]
    public async Task<IActionResult> SetEnabled(bool enabled, CancellationToken ct)
    {
        var row = await db.AppSettings.FirstOrDefaultAsync(x => x.Key == SimulatorStore.EnabledSetting, ct);
        if (row is null) db.AppSettings.Add(row = new AppSetting { Key = SimulatorStore.EnabledSetting });
        row.Value = enabled ? "true" : "false";
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(User.Identity!.Name!, enabled ? "Simulator API switched on" : "Simulator API switched off", "SYS_Settings Simulator.Enabled",
            ip: HttpContext.Connection.RemoteIpAddress?.ToString(), ct: ct);
        TempData["Info"] = enabled ? "The Simulator API is on. The simulator can load and save its data." : "The Simulator API is off. The simulator cannot connect.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("clear")]
    public async Task<IActionResult> Clear(CancellationToken ct)
    {
        var n = await store.ClearAsync(ct);
        await audit.WriteAsync(User.Identity!.Name!, "Simulator data deleted", "SIM_ tables", $"{n} records", HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        TempData["Info"] = $"Deleted {n} simulator record(s). Devices that the simulator already sent to Bridge stay under Devices.";
        return RedirectToAction(nameof(Index));
    }
}
