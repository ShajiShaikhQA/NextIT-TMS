using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Core.Configuration;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Persistence;
using NextIT.Middleware.Web.Models;

namespace NextIT.Middleware.Web.Controllers;

public sealed class HomeController(MiddlewareDbContext db, IDatabaseSettingsStore store, IConfiguration config) : Controller
{
    /// <summary>Dashboard: database, services (Web / Gateway / Worker) and the main counters.</summary>
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var s = store.Load();
        var since = DateTime.Today.ToUniversalTime();
        var offlineSetting = await db.AppSettings.AsNoTracking().Where(x => x.Key == NextIT.Middleware.Infrastructure.Devices.DeviceWatchdog.OfflineSetting).Select(x => x.Value).FirstOrDefaultAsync(ct);
        var onlineSince = DateTime.UtcNow.AddSeconds(-(int.TryParse(offlineSetting, out var os) && os >= 30 ? os : NextIT.Middleware.Infrastructure.Devices.DeviceWatchdog.DefaultOfflineSeconds));
        var heartbeats = await db.ServiceHeartbeats.AsNoTracking().OrderBy(x => x.ServiceName).ToListAsync(ct);

        var vm = new DashboardViewModel
        {
            Server = s?.Server ?? "(from configuration)",
            Database = s?.Database ?? "",
            Authentication = s?.Authentication.ToString() ?? "",
            Devices = await db.Devices.CountAsync(d => d.Status != DeviceStatus.Blocked, ct),
            DevicesOnline = await db.Devices.CountAsync(d => d.Status != DeviceStatus.Blocked && d.Connection == ConnectionState.Online && d.LastSeenUtc >= onlineSince, ct),
            DevicesPending = await db.Devices.CountAsync(d => d.Status == DeviceStatus.Pending, ct),
            PunchesToday = await db.DevicePunches.CountAsync(x => x.PunchUtc >= since, ct),
            Users = await db.Users.CountAsync(ct),
            PendingEnrollments = await db.EnrollmentRequests.CountAsync(r => r.Status == EnrollmentStatus.Pending, ct),
            PendingOutbox = await db.OutboxEvents.CountAsync(x => x.DeliveredUtc == null, ct),
            OpenErrors = await db.SysErrorLogs.CountAsync(x => !x.IsResolved, ct),
            GatewayUrl = GatewaySettings.Load(BridgeHome.Path) is { } gw ? $"http://localhost:{gw.Port}" : config["Middleware:GatewayUrl"] ?? "",
            Services = heartbeats
                .Select(h => new ServiceStatus(h.ServiceName, h.MachineName, h.Version, h.LastSeenUtc, DateTime.UtcNow - h.LastSeenUtc < TimeSpan.FromSeconds(45)))
                .ToList()
        };

        // Show the three services even before they have reported once.
        foreach (var name in new[] { "Web", "Gateway", "Worker" })
            if (vm.Services.All(x => x.Name != name)) vm.Services.Add(new ServiceStatus(name, "", "", null, false));

        return View(vm);
    }

    [AllowAnonymous]
    public IActionResult Error() => View();
}
