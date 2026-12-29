using NextIT.Middleware.Core.Devices;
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

using NextIT.Middleware.Web.Localization;
using static NextIT.Middleware.Web.Localization.Texts;

namespace NextIT.Middleware.Web.Controllers;

/// <summary>Devices: list, details, approve / block, commands, and the punches they sent (Device logs).</summary>
[Route("devices")]
public sealed class DevicesController(MiddlewareDbContext db, NotificationService notifications, AuditService audit,
    NextIT.Middleware.Infrastructure.Access.AccessRuleService accessRules, ILogger<DevicesController> log) : Controller
{
    private const int PageSize = 50;

    [HttpGet("")]
    public async Task<IActionResult> Index(string? status, string? q, CancellationToken ct)
    {
        status = (status ?? "all").ToLowerInvariant();
        var offlineAfter = await OfflineAfterSecondsAsync(ct);
        var cutoff = DateTime.UtcNow.AddSeconds(-offlineAfter);
        var all = db.Devices.AsNoTracking();
        var query = status switch
        {
            "pending" => all.Where(d => d.Status == DeviceStatus.Pending),
            "approved" => all.Where(d => d.Status == DeviceStatus.Approved),
            "blocked" => all.Where(d => d.Status == DeviceStatus.Blocked),
            "online" => all.Where(d => d.Connection == ConnectionState.Online && d.LastSeenUtc >= cutoff),
            "offline" => all.Where(d => !(d.Connection == ConnectionState.Online && d.LastSeenUtc >= cutoff)),
            _ => all
        };
        if (!string.IsNullOrWhiteSpace(q))
            query = query.Where(d => d.Name.Contains(q) || d.SerialNumber.Contains(q) || (d.Location != null && d.Location.Contains(q)) || (d.IpAddress != null && d.IpAddress.Contains(q)));

        var today = DateTime.Today.ToUniversalTime();
        var vm = new DeviceListViewModel
        {
            Status = status,
            Q = q,
            OfflineAfterSeconds = offlineAfter,
            Items = await query.OrderBy(d => d.Status).ThenBy(d => d.Name).ToListAsync(ct),
            PunchesToday = await db.DevicePunches.Where(p => p.PunchUtc >= today).GroupBy(p => p.DeviceId)
                .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct),
            UsersOnDevice = await db.UserDeviceSyncs.Where(s => s.State == UserSyncState.Confirmed).GroupBy(s => s.DeviceId)
                .Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct),
            Counts = new Dictionary<string, int>
            {
                ["all"] = await all.CountAsync(ct),
                ["pending"] = await all.CountAsync(d => d.Status == DeviceStatus.Pending, ct),
                ["approved"] = await all.CountAsync(d => d.Status == DeviceStatus.Approved, ct),
                ["blocked"] = await all.CountAsync(d => d.Status == DeviceStatus.Blocked, ct),
                ["online"] = await all.CountAsync(d => d.Connection == ConnectionState.Online && d.LastSeenUtc >= cutoff, ct),
                ["offline"] = await all.CountAsync(d => !(d.Connection == ConnectionState.Online && d.LastSeenUtc >= cutoff), ct)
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

    [HttpPost("{id:long}"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> Save(long id, [Bind(Prefix = "Form")] DeviceEditForm form, CancellationToken ct)
    {
        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (device is null) return NotFound();
        if (!DeviceTime.IsKnown(form.TimeZone)) ModelState.AddModelError("Form.TimeZone", T("Unknown time zone. Use an IANA name such as Asia/Qatar."));
        if (!DeviceKinds.IsValid(form.Kind)) ModelState.AddModelError("Form.Kind", T("Choose In, Out, In/Out, Enroll or Access Control."));
        if (!ModelState.IsValid)
        {
            var vm = (await LoadDetailAsync(id, ct))!;
            vm.Form = form;
            return View("Detail", vm);
        }

        device.Name = form.Name.Trim();
        device.Location = string.IsNullOrWhiteSpace(form.Location) ? null : form.Location.Trim();
        device.NameAr = string.IsNullOrWhiteSpace(form.NameAr) ? null : form.NameAr.Trim();
        device.LocationAr = string.IsNullOrWhiteSpace(form.LocationAr) ? null : form.LocationAr.Trim();
        device.TimeZone = form.TimeZone.Trim();
        (device.DeviceType, device.Direction) = DeviceKinds.Split(form.Kind, form.Direction);
        device.IsSimulated = form.IsSimulated;
        device.UpdatedUtc = DateTime.UtcNow;
        device.EditedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(User.Identity!.Name!, "Device updated", $"DEV_Devices #{id} {device.SerialNumber}", $"{device.Name}, {device.Location}, {device.TimeZone}, {device.DeviceType}, {device.Direction}", Ip(), ct);
        await accessRules.DeviceChangedAsync(id, User.Identity!.Name!, ct);
        TempData["Info"] = T("Device details saved.");
        return RedirectToAction(nameof(Detail), new { id });
    }

    [HttpPost("{id:long}/approve"), Authorize(Policy = "Manage")]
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
        await accessRules.DeviceChangedAsync(id, User.Identity!.Name!, ct);
        log.LogInformation("Device {Serial} ({Name}) approved by {User}", device.SerialNumber, device.Name, User.Identity!.Name);
        TempData["Info"] = T("{0} is approved. Its punches now count.", device.Name);
        return RedirectToAction(nameof(Detail), new { id });
    }

    [HttpPost("{id:long}/block"), Authorize(Policy = "Manage")]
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
        TempData["Info"] = T("{0} is blocked. Bridge now refuses its requests.", device.Name);
        return RedirectToAction(nameof(Detail), new { id });
    }

    [HttpPost("{id:long}/unblock"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> Unblock(long id, CancellationToken ct)
    {
        var device = await db.Devices.FirstOrDefaultAsync(d => d.Id == id, ct);
        if (device is null) return NotFound();
        device.Status = DeviceStatus.Pending;
        device.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(User.Identity!.Name!, "Device unblocked", $"DEV_Devices #{id} {device.SerialNumber}", ip: Ip(), ct: ct);
        TempData["Info"] = T("{0} is no longer blocked and waits for approval.", device.Name);
        return RedirectToAction(nameof(Detail), new { id });
    }

    /// <summary>Starts an operation (upload logs, sync clock, reboot …) by queuing its command for the next heartbeat.</summary>
    [HttpPost("{id:long}/operations"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> Operation(long id, string operation, CancellationToken ct)
    {
        var device = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct);
        if (device is null) return NotFound();
        var op = ZkPushProtocol.Operations.FirstOrDefault(o => o.Key == operation);
        var deviceNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, DeviceTime.Zone(device.TimeZone));
        var command = op is null ? null : ZkPushProtocol.CommandFor(op.Key, deviceNow);
        if (op is null || command is null)
        {
            TempData["Error"] = T("Unknown operation.");
            return RedirectToAction(nameof(Detail), new { id });
        }
        if (device.Status == DeviceStatus.Blocked || (device.Status == DeviceStatus.Pending && !op.ReadOnly))
        {
            TempData["Error"] = device.Status == DeviceStatus.Blocked
                ? T("The device is blocked; unblock and approve it first.")
                : T("Approve the device first. Only \"{0}\" works while it waits for approval.", T(ZkPushProtocol.Operations.First(o => o.ReadOnly).Label));
            return RedirectToAction(nameof(Detail), new { id });
        }

        db.DeviceCommands.Add(new DeviceCommand { DeviceId = id, Command = command, CreatedBy = User.Identity!.Name! });
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(User.Identity!.Name!, "Device operation", $"DEV_Devices #{id} {device.SerialNumber}", $"{op.Label}: {command}", Ip(), ct);
        TempData["Info"] = T("\"{0}\" sent. The device runs it on its next heartbeat (about 10 seconds).", T(op.Label));
        return RedirectToAction(nameof(Detail), new { id });
    }

    /// <summary>
    /// Deletes the device and everything Bridge stored for it: punches, photos (also the files), uploads, commands, history.
    /// A device that is still running and connects again comes back as a new device waiting for approval.
    /// </summary>
    [HttpPost("{id:long}/delete"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> Delete(long id, CancellationToken ct)
    {
        var device = await db.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct);
        if (device is null) return NotFound();

        var photoPaths = await db.DevicePhotos.Where(x => x.DeviceId == id).Select(x => x.RelativePath).ToListAsync(ct);
        var punches = await db.DevicePunches.Where(x => x.DeviceId == id).ExecuteDeleteAsync(ct);
        var photos = await db.DevicePhotos.Where(x => x.DeviceId == id).ExecuteDeleteAsync(ct);
        await db.NormalizedEvents.Where(x => x.DeviceId == id).ExecuteDeleteAsync(ct);
        await db.RawDeviceLogs.Where(x => x.DeviceId == id).ExecuteDeleteAsync(ct);
        await db.Notifications.Where(x => x.DeviceId == id).ExecuteDeleteAsync(ct);
        await db.Devices.Where(x => x.Id == id).ExecuteDeleteAsync(ct); // commands, checkpoints and history go with it

        var root = Path.GetFullPath(MiddlewarePaths.PhotosFolder);
        foreach (var rel in photoPaths)
        {
            try
            {
                var full = Path.GetFullPath(Path.Combine(root, rel));
                if (full.StartsWith(root, StringComparison.OrdinalIgnoreCase) && System.IO.File.Exists(full)) System.IO.File.Delete(full);
            }
            catch (IOException) { /* a locked photo stays on disk */ }
        }

        await audit.WriteAsync(User.Identity!.Name!, "Device deleted", $"DEV_Devices #{id} {device.SerialNumber}",
            $"{device.Name}; {punches} punches, {photos} photos removed", Ip(), ct);
        log.LogInformation("Device {Serial} ({Name}) deleted by {User} with {Punches} punches and {Photos} photos", device.SerialNumber, device.Name, User.Identity!.Name, punches, photos);
        TempData["Info"] = T("{0} deleted with {1} punch(es) and {2} photo(s).", device.Name, punches, photos);
        return RedirectToAction(nameof(Index));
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

        var names = await db.Devices.AsNoTracking().OrderBy(d => d.Name).Select(d => new { d.Id, d.Name, d.NameAr }).ToListAsync(ct);
        var nameById = names.ToDictionary(x => x.Id, x => Pick(x.Name, x.NameAr));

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
            Devices = names.Select(x => (x.Id, Pick(x.Name, x.NameAr))).ToList(),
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
            Users = (await (from s in db.UserDeviceSyncs.AsNoTracking()
                           join u in db.Users.AsNoTracking() on s.UserId equals u.Id
                           where s.DeviceId == id && s.State != UserSyncState.Removed
                           orderby u.Name
                           select new { u.Id, u.EmployeeNo, u.Name, u.NameAr, s.State, s.UpdatedUtc }).ToListAsync(ct)).Select(x => new DeviceUserRow(x.Id, x.EmployeeNo, Pick(x.Name, x.NameAr), x.State, x.UpdatedUtc)).ToList(),
            OfflineAfterSeconds = await OfflineAfterSecondsAsync(ct)
        };
    }

    private async Task<int> OfflineAfterSecondsAsync(CancellationToken ct)
    {
        var setting = await db.AppSettings.AsNoTracking().Where(x => x.Key == DeviceWatchdog.OfflineSetting).Select(x => x.Value).FirstOrDefaultAsync(ct);
        return int.TryParse(setting, out var s) && s >= 30 ? s : DeviceWatchdog.DefaultOfflineSeconds;
    }

    private string? Ip() => HttpContext.Connection.RemoteIpAddress?.ToString();
}
