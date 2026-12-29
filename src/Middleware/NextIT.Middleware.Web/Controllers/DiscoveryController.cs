using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Devices;
using NextIT.Middleware.Infrastructure.Persistence;
using NextIT.Middleware.Infrastructure.Security;
using NextIT.Middleware.Infrastructure.Simulator;
using NextIT.Middleware.Web.Models;

using NextIT.Middleware.Web.Localization;
using static NextIT.Middleware.Web.Localization.Texts;

namespace NextIT.Middleware.Web.Controllers;

/// <summary>
/// Devices → Discover: simulated devices known to Bridge, a network scan of an IP range, and adding a device by hand.
/// A device added here is approved straight away (an Admin chose it).
/// </summary>
[Authorize(Policy = "Manage")]
[Route("devices/discover")]
public sealed class DiscoveryController(MiddlewareDbContext db, AuditService audit, IWebHostEnvironment env, ILogger<DiscoveryController> log) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? from, string? to, string? ports, string? ip, int? port, CancellationToken ct)
    {
        var vm = await LoadAsync(ct);
        vm.From = from;
        vm.To = to;
        if (!string.IsNullOrWhiteSpace(ports)) vm.Ports = ports;
        if (!string.IsNullOrWhiteSpace(ip)) { vm.Manual.IpAddress = ip; vm.Manual.Port = port ?? 4370; }

        if (!string.IsNullOrWhiteSpace(from))
        {
            vm.Scanned = true;
            var portList = vm.Ports.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(p => int.TryParse(p, out var n) ? n : 0).Where(n => n is > 0 and < 65536).Distinct().Take(10).ToList();
            if (portList.Count == 0) vm.ScanError = "Enter at least one port, e.g. 4370.";
            else if (!NetworkScanner.TryParseRange(from, to, out var first, out var last, out var error)) vm.ScanError = error;
            else
            {
                var sw = Stopwatch.StartNew();
                var hits = await NetworkScanner.ScanAsync(first, last, portList, TimeSpan.FromMilliseconds(500), ct);
                vm.ScanSeconds = sw.Elapsed.TotalSeconds;
                var byIp = await db.Devices.AsNoTracking().Where(d => d.IpAddress != null).Select(d => new { d.Id, d.IpAddress })
                    .ToListAsync(ct);
                vm.Results = hits.Select(h => new ScanResultRow(h.IpAddress, h.Port, PortHint(h.Port),
                    byIp.FirstOrDefault(d => d.IpAddress == h.IpAddress)?.Id, null)).ToList();
                // Simulated devices answer for their virtual address, as the design says.
                vm.Results.AddRange(vm.Simulated.Where(s => NetworkScanner.InRange(s.IpAddress, first, last))
                    .Select(s => new ScanResultRow(s.IpAddress!, 4370, $"Simulated {s.Model} \"{s.Name}\"", s.BridgeDeviceId, s.SerialNumber)));
                log.LogInformation("Network scan {From}–{To} ports {Ports} by {User}: {Hits} found in {Seconds:0.0}s",
                    NetworkScanner.ToText(first), NetworkScanner.ToText(last), string.Join(",", portList), User.Identity!.Name, vm.Results.Count, vm.ScanSeconds);
            }
        }
        return View(vm);
    }

    /// <summary>Adds one simulated device to Bridge, approved, with the details the simulator has.</summary>
    [HttpPost("simulated/{simId}")]
    public async Task<IActionResult> AddSimulated(string simId, CancellationToken ct)
    {
        var sim = await db.SimDevices.AsNoTracking().FirstOrDefaultAsync(x => x.Id == simId, ct);
        if (sim is null) return NotFound();
        var added = await AddSimulatedAsync(sim, ct);
        TempData[added is null ? "Error" : "Info"] = added is null ? T("That device is already in Bridge.") : T("{0} added and approved.", added.Shown());
        return added is null ? RedirectToAction(nameof(Index)) : RedirectToAction("Detail", "Devices", new { id = added.Id });
    }

    [HttpPost("simulated")]
    public async Task<IActionResult> AddAllSimulated(CancellationToken ct)
    {
        var count = 0;
        foreach (var sim in await db.SimDevices.AsNoTracking().ToListAsync(ct))
            if (await AddSimulatedAsync(sim, ct) is not null) count++;
        TempData["Info"] = count == 0 ? T("All simulated devices are already in Bridge.") : T("{0} simulated device(s) added and approved.", count);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("manual")]
    public async Task<IActionResult> AddManual([Bind(Prefix = "Manual")] ManualDeviceForm form, CancellationToken ct)
    {
        if (!NetworkScanner.TryIpv4(form.IpAddress, out _)) ModelState.AddModelError("Manual.IpAddress", T("Enter an IPv4 address, e.g. 192.168.1.201."));
        if (!DeviceTime.IsKnown(form.TimeZone)) ModelState.AddModelError("Manual.TimeZone", T("Unknown time zone."));
        if (form.Protocol is not ("Push" or "Pull")) ModelState.AddModelError("Manual.Protocol", T("Choose Push or Pull."));
        if (!NextIT.Middleware.Core.Devices.DeviceKinds.IsValid(form.Kind)) ModelState.AddModelError("Manual.Kind", T("Choose In, Out, In/Out, Enroll or Access Control."));
        var serial = form.SerialNumber.Trim();
        if (await db.Devices.AnyAsync(d => d.SerialNumber == serial, ct)) ModelState.AddModelError("Manual.SerialNumber", T("A device with this serial number is already in Bridge."));
        if (!ModelState.IsValid)
        {
            var vm = await LoadAsync(ct);
            vm.Manual = form;
            return View("Index", vm);
        }

        var (type, direction) = NextIT.Middleware.Core.Devices.DeviceKinds.Split(form.Kind, form.Direction);
        var device = new Device
        {
            SerialNumber = serial, Name = string.IsNullOrWhiteSpace(form.Name) ? serial : form.Name.Trim(), Vendor = form.Vendor, Model = form.Model,
            IpAddress = form.IpAddress.Trim(), Port = form.Port, Protocol = form.Protocol, Location = form.Location,
            NameAr = string.IsNullOrWhiteSpace(form.NameAr) ? null : form.NameAr.Trim(),
            DeviceType = type, Direction = direction, TimeZone = form.TimeZone,
            Status = DeviceStatus.Approved, ApprovedBy = User.Identity!.Name, ApprovedUtc = DateTime.UtcNow, EditedUtc = DateTime.UtcNow
        };
        db.Devices.Add(device);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(User.Identity!.Name!, "Device added manually", $"DEV_Devices #{device.Id} {device.SerialNumber}",
            $"{device.Protocol} {device.IpAddress}:{device.Port}", HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        TempData["Info"] = device.Protocol == "Pull"
            ? T("{0} added. Bridge polling Pull devices comes in a later version; until then the device shows as never connected.", device.Name)
            : T("{0} added. It connects when the device is set to push to this Bridge.", device.Name);
        return RedirectToAction("Detail", "Devices", new { id = device.Id });
    }

    private async Task<Device?> AddSimulatedAsync(SimDevice sim, CancellationToken ct)
    {
        var row = SimulatedDeviceRow.From(sim.Id, sim.Data, new Dictionary<string, long>());
        if (row.SerialNumber.Length == 0 || await db.Devices.AnyAsync(d => d.SerialNumber == row.SerialNumber, ct)) return null;
        var device = new Device
        {
            SerialNumber = row.SerialNumber, Name = row.Name, Vendor = "ZKTeco", Model = row.Model, Firmware = row.Firmware,
            IpAddress = row.IpAddress, Port = row.Protocol == "Pull" ? 4370 : null, Protocol = row.Protocol, Location = row.Location,
            DeviceType = row.Type is "Access" or "Enroll" ? row.Type : "Attendance", Direction = row.Direction is "In" or "Out" ? row.Direction : "InOut",
            TimeZone = DeviceTime.IsKnown(row.TimeZone) ? row.TimeZone : "Asia/Qatar", IsSimulated = true,
            Status = DeviceStatus.Approved, ApprovedBy = User.Identity!.Name, ApprovedUtc = DateTime.UtcNow
        };
        db.Devices.Add(device);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(User.Identity!.Name!, "Simulated device added", $"DEV_Devices #{device.Id} {device.SerialNumber}", device.Name,
            HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        return device;
    }

    private async Task<DiscoveryViewModel> LoadAsync(CancellationToken ct)
    {
        var value = await db.AppSettings.AsNoTracking().Where(x => x.Key == SimulatorStore.EnabledSetting).Select(x => x.Value).FirstOrDefaultAsync(ct);
        var bridgeIds = await db.Devices.AsNoTracking().ToDictionaryAsync(d => d.SerialNumber, d => d.Id, ct);
        var sims = await db.SimDevices.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct);
        var local = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(a => a.Address.ToString()).Distinct().ToList();
        return new DiscoveryViewModel
        {
            SimulatorEnabled = bool.TryParse(value, out var on) ? on : env.IsDevelopment(),
            Simulated = sims.Select(s => SimulatedDeviceRow.From(s.Id, s.Data, bridgeIds)).ToList(),
            LocalAddresses = local
        };
    }

    private static string PortHint(int port) => port switch
    {
        4370 => "ZKTeco device (TCP 4370)",
        8000 => "Hikvision device (SDK 8000)",
        80 => "Web interface (HTTP 80) – Hikvision, Dahua, others",
        443 => "Web interface (HTTPS 443)",
        _ => $"Open port {port}"
    };
}
