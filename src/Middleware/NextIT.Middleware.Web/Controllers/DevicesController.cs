using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NextIT.Adapters.ZKTeco;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Configuration;
using NextIT.Middleware.Infrastructure.Devices;
using NextIT.Middleware.Infrastructure.Notifications;
using NextIT.Middleware.Infrastructure.Persistence;
using NextIT.Middleware.Infrastructure.Security;
using NextIT.Middleware.Web.Models;

namespace NextIT.Middleware.Web.Controllers;

/// <summary>Devices: list, details, approve / block, commands, and the punches they sent (Device logs).</summary>
[Route("devices")]
public sealed class DevicesController(MiddlewareDbContext db, NotificationService notifications, AuditService audit, ILogger<DevicesController> log) : Controller
{
    private const int PageSize = 50;

    [HttpGet("")]
    public async Task<IActionResult> Index(string? status, string? q, CancellationToken ct)
    {
        status = (status ?? "all").ToLowerInvariant();
        var all = db.Devices.AsNoTracking();
        var query = status switch
        {
            "pending" => all.Where(d => d.Status == DeviceStatus.Pending),
            "approved" => all.Where(d => d.Status == DeviceStatus.Approved),
            "blocked" => all.Where(d => d.Status == DeviceStatus.Blocked),
            "online" => all.Where(d => d.Connection == ConnectionState.Online),
            "offline" => all.Where(d => d.Connection != ConnectionState.Online),
            _ => all
        };
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(d => d.Name.Contains(q) || d.SerialNumber.Contains(q) || (d.Location != null && d.Location.Contains(q)) || (d.IpAddress != null && d.IpAddress.Contains(q)));

        var today = DateTime.Today.ToUniversalTime();
        var vm = new DeviceListViewModel
        {
            Status = status,
            Q = q,
            Items = await query.OrderBy(d => d.Status).ThenBy(d => d.Name).ToListAsync(ct),
            PunchesToday = await db.DevicePunches.Where(p => p.PunchUtc >= today).GroupBy(p => p.DeviceId)
                .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct),
            Counts = new Dictionary<string, int>
            {
                ["all"] = await all.CountAsync(ct),
                ["pending"] = await all.CountAsync(d => d.Status == DeviceStatus.Pending, ct),
                ["approved"] = await all.CountAsync(d => d.Status == DeviceStatus.Approved, ct),
                ["blocked"] = await all.CountAsync(d => d.Status == DeviceStatus.Blocked, ct),
                ["online"] = await all.CountAsync(d => d.Connection == ConnectionState.Online, ct),
                ["offline"] = await all.CountAsync(d => d.Connection != ConnectionState.Online, ct)
            }
        };
        return View(vm);
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Detail(long id, CancellationToken ct)
    {
        var vm = await LoadDetailAsync(id, ct);
        return vm is null ? NotFound() : View(vm);
    }

    [HttpPost("{id:long}"), Authorize(Policy = "Admin")]
    public async Task<IActionResult> Save(long id, [Bind(Prefix = "Form")] DeviceEditForm form, CancellationToken ct)
    {
        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (device is null) return NotFound();
        if (!DeviceTime.IsKnown(form.TimeZone)) ModelState.AddModelError("Form.TimeZone", "Unknown time zone. Use an IANA name such as Asia/Qatar.");
        if (form.DeviceType is not ("Attendance" or "Access")) ModelState.AddModelError("Form.DeviceType", "Choose Attendance or Access.");
        if (!ModelState.IsValid)
        {
            var vm = (await LoadDetailAsync(id, ct))!;
            vm.Form = form;
            return View("Detail", vm);
        }

        device.Name = form.Name.Trim();
        device.Location = string.IsNullOrWhiteSpace(form.Location) ? null : form.Location.Trim();
        device.TimeZone = form.TimeZone.Trim();
        device.DeviceType = form.DeviceType;
        device.IsSimulated = form.IsSimulated;
        device.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(User.Identity!.Name!, "Device updated", $"DEV_Devices #{id} {device.SerialNumber}", $"{device.Name}, {device.Location}, {device.TimeZone}, {device.DeviceType}", Ip(), ct);
        TempData["Info"] = "Device details saved.";
        return RedirectToAction(nameof(Detail), new { id });
    }

    [HttpPost("{id:long}/approve"), Authorize(Policy = "Admin")]
    public async Task<IActionResult> Approve(long id, CancellationToken ct)
    {
        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (device is null) return NotFound();
        device.Status = DeviceStatus.Approved;
        device.ApprovedBy = User.Identity!.Name;
        device.ApprovedUtc = DateTime.UtcNow;
        device.UpdatedUtc = DateTime.UtcNow;
        // Ask the device for its model and firmware on its next heartbeat.
        db.DeviceCommands.Add(new DeviceCommand { DeviceId = id, Command = "INFO", CreatedBy = User.Identity!.Name! });
        await db.SaveChangesAsync(ct);
        await notifications.ResolveAsync($"device-pending:{id}", ct);
        await audit.WriteAsync(User.Identity!.Name!, "Device approved", $"DEV_Devices #{id} {device.SerialNumber}", ip: Ip(), ct: ct);
        log.LogInformation("Device {Serial} ({Name}) approved by {User}", device.SerialNumber, device.Name, User.Identity!.Name);
        TempData["Info"] = $"{device.Name} is approved. Its punches now count.";
        return RedirectToAction(nameof(Detail), new { id });
    }

    [HttpPost("{id:long}/block"), Authorize(Policy = "Admin")]
    public async Task<IActionResult> Block(long id, CancellationToken ct)
    {
        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (device is null) return NotFound();
        device.Status = DeviceStatus.Blocked;
        device.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await notifications.ResolveAsync($"device-pending:{id}", ct);
        await notifications.ResolveAsync($"device-offline:{id}", ct);
        await audit.WriteAsync(User.Identity!.Name!, "Device blocked", $"DEV_Devices #{id} {device.SerialNumber}", ip: Ip(), ct: ct);
        log.LogInformation("Device {Serial} ({Name}) blocked by {User}", device.SerialNumber, device.Name, User.Identity!.Name);
        TempData["Info"] = $"{device.Name} is blocked. Bridge now refuses its requests.";
        return RedirectToAction(nameof(Detail), new { id });
    }

    [HttpPost("{id:long}/unblock"), Authorize(Policy = "Admin")]
    public async Task<IActionResult> Unblock(long id, CancellationToken ct)
    {
        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (device is null) return NotFound();
        device.Status = DeviceStatus.Pending;
        device.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(User.Identity!.Name!, "Device unblocked", $"DEV_Devices #{id} {device.SerialNumber}", ip: Ip(), ct: ct);
        TempData["Info"] = $"{device.Name} is no longer blocked and waits for approval.";
        return RedirectToAction(nameof(Detail), new { id });
    }

    [HttpPost("{id:long}/commands"), Authorize(Policy = "Admin")]
    public async Task<IActionResult> Command(long id, string command, CancellationToken ct)
    {
        var device = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct);
        if (device is null) return NotFound();
        if (!ZkPushProtocol.AdminCommands.ContainsKey(command ?? ""))
        {
            TempData["Error"] = "Unknown command.";
            return RedirectToAction(nameof(Detail), new { id });
        }
        db.DeviceCommands.Add(new DeviceCommand { DeviceId = id, Command = command!, CreatedBy = User.Identity!.Name! });
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(User.Identity!.Name!, "Device command queued", $"DEV_Devices #{id} {device.SerialNumber}", command, Ip(), ct);
        TempData["Info"] = device.Status == DeviceStatus.Approved
            ? $"{command} queued. The device receives it on its next heartbeat."
            : $"{command} queued. It is sent once the device is approved.";
        return RedirectToAction(nameof(Detail), new { id });
    }

    [HttpGet("logs")]
    public async Task<IActionResult> Logs([FromQuery] PunchFilter f, CancellationToken ct)
    {
        var q = db.DevicePunches.AsNoTracking().AsQueryable();
        if (f.Device is { } dev) q = q.Where(p => p.DeviceId == dev);
        if (!string.IsNullOrWhiteSpace(f.User)) q = q.Where(p => p.UserPin == f.User.Trim());
        if (f.From is { } from) q = q.Where(p => p.PunchTimeLocal >= from.Date);
        if (f.To is { } to) q = q.Where(p => p.PunchTimeLocal < to.Date.AddDays(1));

        f.Page = Math.Max(1, f.Page);
        var total = await q.CountAsync(ct);
        var page = await q.OrderByDescending(p => p.PunchUtc).ThenByDescending(p => p.Id)
            .Skip((f.Page - 1) * PageSize).Take(PageSize).ToListAsync(ct);

        var names = await db.Devices.AsNoTracking().OrderBy(d => d.Name).Select(d => new { d.Id, d.Name }).ToListAsync(ct);
        var nameById = names.ToDictionary(x => x.Id, x => x.Name);

        // Photos taken at these punches (same device, user and time).
        var photoIds = new Dictionary<(long, string, DateTime), long>();
        if (page.Count > 0)
        {
            var deviceIds = page.Select(p => p.DeviceId).Distinct().ToList();
            var min = page.Min(p => p.PunchTimeLocal);
            var max = page.Max(p => p.PunchTimeLocal);
            var photos = await db.DevicePhotos.AsNoTracking()
                .Where(x => deviceIds.Contains(x.DeviceId) && x.TakenLocal >= min && x.TakenLocal <= max && x.UserPin != null)
                .Select(x => new { x.Id, x.DeviceId, x.UserPin, x.TakenLocal }).ToListAsync(ct);
            foreach (var p in photos) photoIds.TryAdd((p.DeviceId, p.UserPin!, p.TakenLocal!.Value), p.Id);
        }

        return View(new PunchListViewModel
        {
            Filter = f,
            Total = total,
            PageSize = PageSize,
            Devices = names.Select(x => (x.Id, x.Name)).ToList(),
            Items = page.Select(p => new PunchRow(p, nameById.GetValueOrDefault(p.DeviceId, $"#{p.DeviceId}"),
                photoIds.TryGetValue((p.DeviceId, p.UserPin, p.PunchTimeLocal), out var pid) ? pid : null)).ToList()
        });
    }

    [HttpGet("photos/{id:long}")]
    public async Task<IActionResult> Photo(long id, CancellationToken ct)
    {
        var photo = await db.DevicePhotos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (photo is null) return NotFound();
        var root = Path.GetFullPath(MiddlewarePaths.PhotosFolder);
        var full = Path.GetFullPath(Path.Combine(root, photo.RelativePath));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(full)) return NotFound();
        return PhysicalFile(full, "image/jpeg");
    }

    private async Task<DeviceDetailViewModel?> LoadDetailAsync(long id, CancellationToken ct)
    {
        var device = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct);
        if (device is null) return null;
        var setting = await db.AppSettings.AsNoTracking().Where(x => x.Key == DeviceWatchdog.OfflineSetting).Select(x => x.Value).FirstOrDefaultAsync(ct);
        return new DeviceDetailViewModel
        {
            Device = device,
            Form = DeviceEditForm.From(device),
            History = await db.DeviceStatusChanges.AsNoTracking().Where(x => x.DeviceId == id).OrderByDescending(x => x.ChangedUtc).Take(15).ToListAsync(ct),
            RecentPunches = await db.DevicePunches.AsNoTracking().Where(x => x.DeviceId == id).OrderByDescending(x => x.PunchUtc).ThenByDescending(x => x.Id).Take(15).ToListAsync(ct),
            Commands = await db.DeviceCommands.AsNoTracking().Where(x => x.DeviceId == id).OrderByDescending(x => x.Id).Take(10).ToListAsync(ct),
            RawUploads = await db.RawDeviceLogs.AsNoTracking().Where(x => x.DeviceId == id).OrderByDescending(x => x.Id).Take(10)
                .Select(x => new RawUploadRow(x.Id, x.Kind, x.ReceivedUtc, x.Payload.Length)).ToListAsync(ct),
            TotalPunches = await db.DevicePunches.CountAsync(x => x.DeviceId == id, ct),
            TotalPhotos = await db.DevicePhotos.CountAsync(x => x.DeviceId == id, ct),
            OfflineAfterSeconds = int.TryParse(setting, out var s) && s >= 30 ? s : DeviceWatchdog.DefaultOfflineSeconds
        };
    }

    private string? Ip() => HttpContext.Connection.RemoteIpAddress?.ToString();
}
