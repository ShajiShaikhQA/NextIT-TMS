using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Core.Configuration;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Persistence;
using NextIT.Middleware.Infrastructure.Security;
using NextIT.Middleware.Infrastructure.Simulator;

using static NextIT.Middleware.Web.Localization.Texts;

namespace NextIT.Middleware.Web.Controllers;

public sealed record SimulatorSettingsViewModel(bool Enabled, bool IsDefault, int Devices, int People, int Attempts, DateTime? LastChangeUtc, string GatewayUrl,
    string? PhotoFolder, bool PhotoFolderExists, int PhotoCount);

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
        var folder = await db.AppSettings.AsNoTracking().Where(x => x.Key == SimulatorPhotos.FolderSetting).Select(x => x.Value).FirstOrDefaultAsync(ct);
        var exists = folder is not null && Directory.Exists(folder);
        return View(new SimulatorSettingsViewModel(
            bool.TryParse(value, out var on) ? on : env.IsDevelopment(), value is null, devices, people, attempts, last, gateway,
            folder, exists, exists ? SimulatorPhotos.List(folder).Count : 0));
    }

    [HttpPost("photos")]
    public async Task<IActionResult> SetPhotoFolder(string? folder, CancellationToken ct)
    {
        var clean = SimulatorPhotos.Clean(folder);
        if (clean is not null && !Path.IsPathFullyQualified(clean))
        {
            TempData["Error"] = T("Enter the full path of the folder, for example C:\\Photos\\People.");
            return RedirectToAction(nameof(Index));
        }
        var row = await db.AppSettings.FirstOrDefaultAsync(x => x.Key == SimulatorPhotos.FolderSetting, ct);
        if (clean is null)
        {
            if (row is not null) db.AppSettings.Remove(row);
        }
        else
        {
            if (row is null) db.AppSettings.Add(row = new AppSetting { Key = SimulatorPhotos.FolderSetting });
            row.Value = clean;
        }
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(User.Identity!.Name!, clean is null ? "Simulator photo folder cleared" : "Simulator photo folder set", "SYS_Settings Simulator.PhotoFolder",
            clean, HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        if (clean is null) TempData["Info"] = T("Photo folder cleared. New simulator users get drawn avatars.");
        else if (!Directory.Exists(clean)) TempData["Error"] = T("Saved, but the folder {0} was not found on this PC (or Bridge may not read it).", clean);
        else TempData["Info"] = T("Photo folder saved: {0} image(s) found. Reload the simulator to use them.", SimulatorPhotos.List(clean).Count);
        return RedirectToAction(nameof(Index));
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
        TempData["Info"] = enabled ? T("The Simulator API is on. The simulator can load and save its data.") : T("The Simulator API is off. The simulator cannot connect.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("clear")]
    public async Task<IActionResult> Clear(CancellationToken ct)
    {
        var n = await store.ClearAsync(ct);
        await audit.WriteAsync(User.Identity!.Name!, "Simulator data deleted", "SIM_ tables", $"{n} records", HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        TempData["Info"] = T("Deleted {0} simulator record(s). Devices that the simulator already sent to Bridge stay under Devices.", n);
        return RedirectToAction(nameof(Index));
    }
}
