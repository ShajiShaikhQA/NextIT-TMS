using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Core.Configuration;
using NextIT.Middleware.Infrastructure.Persistence;
using NextIT.Middleware.Web.Models;

namespace NextIT.Middleware.Web.Controllers;

public sealed class HomeController(MiddlewareDbContext db, IDatabaseSettingsStore store, IConfiguration config) : Controller
{
    /// <summary>Dashboard: database, services (Web / Gateway / Worker) and the main counters.</summary>
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var s = store.Load();
        var since = DateTime.UtcNow.Date;
        var heartbeats = await db.ServiceHeartbeats.AsNoTracking().OrderBy(x => x.ServiceName).ToListAsync(ct);

        var vm = new DashboardViewModel
        {
            Server = s?.Server ?? "(from configuration)",
            Database = s?.Database ?? "",
            Authentication = s?.Authentication.ToString() ?? "",
            Devices = await db.Devices.CountAsync(ct),
            UnprocessedLogs = await db.RawDeviceLogs.CountAsync(x => x.ProcessedUtc == null, ct),
            EventsToday = await db.NormalizedEvents.CountAsync(x => x.ReceivedUtc >= since, ct),
            OpenAlerts = await db.Alerts.CountAsync(x => x.AcknowledgedUtc == null, ct),
            PendingOutbox = await db.OutboxEvents.CountAsync(x => x.DeliveredUtc == null, ct),
            OpenErrors = await db.SysErrorLogs.CountAsync(x => !x.IsResolved, ct),
            GatewayUrl = config["Middleware:GatewayUrl"] ?? "",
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
