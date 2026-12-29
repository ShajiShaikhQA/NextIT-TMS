using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Access;
using NextIT.Middleware.Infrastructure.Devices;
using NextIT.Middleware.Infrastructure.Persistence;
using NextIT.Middleware.Infrastructure.Security;
using NextIT.Middleware.Web.Models;

using NextIT.Middleware.Web.Localization;
using static NextIT.Middleware.Web.Localization.Texts;

namespace NextIT.Middleware.Web.Controllers;

/// <summary>
/// Access control: doors of the access devices (open, lock down, emergency open), access groups, time zones,
/// holidays, anti-passback and door events. Bridge is the master: every rule change is sent to the access devices.
/// </summary>
[Route("access")]
public sealed class AccessController(MiddlewareDbContext db, AccessRuleService rules, UserAccessService userAccess, AuditService audit) : Controller
{
    private string Me => User.Identity!.Name!;
    private string? Ip() => HttpContext.Connection.RemoteIpAddress?.ToString();

    // ---------- doors ----------

    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        await rules.EnsureDefaultsAsync(ct);
        await rules.EnsureDoorsAsync(ct);
        var devices = await db.Devices.AsNoTracking().Where(d => d.DeviceType == "Access").OrderBy(d => d.Name).ToListAsync(ct);
        var doors = await db.AccessDoors.AsNoTracking().OrderBy(d => d.Number).ToListAsync(ct);
        var syncs = await db.AccessRuleSyncs.AsNoTracking().ToDictionaryAsync(s => s.DeviceId, ct);
        return View(new AccessDoorsViewModel
        {
            Devices = devices.Where(d => d.Status == DeviceStatus.Approved)
                .Select(d => new AccessDeviceRow(d, doors.Where(x => x.DeviceId == d.Id).ToList(), syncs.GetValueOrDefault(d.Id))).ToList(),
            NotApproved = devices.Where(d => d.Status != DeviceStatus.Approved).ToList(),
            Groups = await db.AccessGroups.CountAsync(ct),
            ActiveAlarms = await db.AccessEvents.CountAsync(e => e.IsAlarm && e.AcknowledgedUtc == null, ct),
            OfflineAfterSeconds = int.TryParse(await db.AppSettings.AsNoTracking().Where(x => x.Key == DeviceWatchdog.OfflineSetting).Select(x => x.Value).FirstOrDefaultAsync(ct), out var s) && s >= 30
                ? s : DeviceWatchdog.DefaultOfflineSeconds
        });
    }

    [HttpPost("doors/{id:long}/open"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> Open(long id, CancellationToken ct)
    {
        var error = await rules.OpenDoorAsync(id, Me, ct);
        if (error is null) await audit.WriteAsync(Me, "Door opened remotely", $"ACC_Doors #{id}", ip: Ip(), ct: ct);
        Flash(error, T("Open command queued. The door opens on the device's next heartbeat."));
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("doors/mode"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> Mode(long? id, DoorMode mode, CancellationToken ct)
    {
        var n = await rules.SetModeAsync(id, mode, Me, ct);
        await audit.WriteAsync(Me, $"Door mode set to {mode}", id is null ? "all doors" : $"ACC_Doors #{id}", $"{n} door(s)", Ip(), ct);
        TempData["Info"] = T("{0} door(s) set to {1}.", n, AccessDisplay.ModeText(mode));
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("doors/{id:long}"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> SaveDoor(long id, string? name, string? nameAr, int unlockSeconds, int heldOpenSeconds, CancellationToken ct)
    {
        var door = await db.AccessDoors.Include(d => d.Device).FirstOrDefaultAsync(d => d.Id == id, ct);
        if (door is null) return NotFound();
        var n = name?.Trim() ?? "";
        door.CustomName = n.Length > 0;
        door.Name = n.Length > 0 ? (n.Length > 120 ? n[..120] : n) : AccessRuleService.DoorName(door.Device!, door.Number);
        door.NameAr = Short(nameAr, 120);
        door.UnlockSeconds = Math.Clamp(unlockSeconds, 1, 254);
        door.HeldOpenSeconds = Math.Clamp(heldOpenSeconds, 1, 600);
        door.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(Me, "Door changed", $"ACC_Doors #{id}", $"{door.Name}, unlock {door.UnlockSeconds}s, held open {door.HeldOpenSeconds}s", Ip(), ct);
        await SendAsync([door.DeviceId], T("Door saved"), ct);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("devices/{id:long}/anti-passback"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> AntiPassback(long id, bool on, CancellationToken ct)
    {
        var d = await db.Devices.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (d is null) return NotFound();
        d.AntiPassback = on;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(Me, on ? "Anti-passback on" : "Anti-passback off", $"DEV_Devices #{id} {d.SerialNumber}", ip: Ip(), ct: ct);
        await SendAsync([id], T("Anti-passback {0} for {1}", T(on ? "on" : "off"), d.Name), ct);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("send"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> Send(long? deviceId, CancellationToken ct)
    {
        await SendAsync(deviceId is { } id ? [id] : null, T("Rules sent"), ct);
        return RedirectToAction(nameof(Index));
    }

    // ---------- groups ----------

    [HttpGet("groups")]
    public async Task<IActionResult> Groups(CancellationToken ct)
    {
        await rules.EnsureDefaultsAsync(ct);
        var groups = await db.AccessGroups.AsNoTracking().Include(g => g.TimeZone).Include(g => g.Doors).Include(g => g.Users).OrderBy(g => g.Name).ToListAsync(ct);
        var doors = await db.AccessDoors.CountAsync(ct);
        var users = await db.Users.CountAsync(u => u.Status == UserStatus.Active, ct);
        return View(groups.Select(g => new AccessGroupRow(g, g.TimeZone?.Shown() ?? "?", g.AllDoors ? doors : g.Doors.Count, g.AllUsers ? users : g.Users.Count)).ToList());
    }

    [HttpGet("groups/new"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> NewGroup(CancellationToken ct) =>
        View("GroupEdit", await FillAsync(new AccessGroupForm { TimeZoneId = 1 }, ct));

    [HttpGet("groups/{id:int}"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> EditGroup(int id, CancellationToken ct)
    {
        var g = await db.AccessGroups.AsNoTracking().Include(x => x.Doors).Include(x => x.Users).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (g is null) return NotFound();
        return View("GroupEdit", await FillAsync(new AccessGroupForm
        {
            Id = g.Id, Name = g.Name, NameAr = g.NameAr, TimeZoneId = g.TimeZoneId, AllDoors = g.AllDoors, AllUsers = g.AllUsers,
            DoorIds = g.Doors.Select(d => d.DoorId).ToList(), UserIds = g.Users.Select(u => u.UserId).ToList()
        }, ct));
    }

    [HttpPost("groups/save"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> SaveGroup(AccessGroupForm form, CancellationToken ct)
    {
        if (!await db.AccessTimeZones.AnyAsync(z => z.Id == form.TimeZoneId, ct)) ModelState.AddModelError(nameof(form.TimeZoneId), T("Choose a time zone."));
        if (!form.AllDoors && form.DoorIds.Count == 0) ModelState.AddModelError(nameof(form.DoorIds), T("Choose at least one door, or All doors."));
        if (!ModelState.IsValid) return View("GroupEdit", await FillAsync(form, ct));

        var g = form.Id is { } id ? await db.AccessGroups.Include(x => x.Doors).Include(x => x.Users).FirstOrDefaultAsync(x => x.Id == id, ct) : null;
        if (form.Id is not null && g is null) return NotFound();
        if (g is null) db.AccessGroups.Add(g = new AccessGroup());
        g.Name = form.Name.Trim();
        g.NameAr = Short(form.NameAr, 100);
        g.TimeZoneId = form.TimeZoneId;
        g.AllDoors = form.AllDoors;
        g.AllUsers = form.AllUsers;
        g.UpdatedUtc = DateTime.UtcNow;
        g.Doors.Clear();
        g.Users.Clear();
        if (!g.AllDoors) g.Doors.AddRange(form.DoorIds.Distinct().Select(d => new AccessGroupDoor { DoorId = d }));
        if (!g.AllUsers) g.Users.AddRange(form.UserIds.Distinct().Select(u => new AccessGroupUser { UserId = u }));
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(Me, form.Id is null ? "Access group added" : "Access group changed", $"ACC_Groups #{g.Id}", g.Name, Ip(), ct);
        await SendAsync(null, T("Access group \"{0}\" saved", g.Name), ct);
        return RedirectToAction(nameof(Groups));
    }

    [HttpPost("groups/{id:int}/delete"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> DeleteGroup(int id, CancellationToken ct)
    {
        var g = await db.AccessGroups.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (g is null) return NotFound();
        db.AccessGroups.Remove(g);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(Me, "Access group deleted", $"ACC_Groups #{id}", g.Name, Ip(), ct);
        await SendAsync(null, T("Access group \"{0}\" deleted", g.Name), ct);
        return RedirectToAction(nameof(Groups));
    }

    private async Task<AccessGroupForm> FillAsync(AccessGroupForm f, CancellationToken ct)
    {
        await rules.EnsureDoorsAsync(ct);
        f.Zones = await db.AccessTimeZones.AsNoTracking().OrderBy(z => z.Id).ToListAsync(ct);
        f.Doors = (await db.AccessDoors.AsNoTracking().Include(d => d.Device).OrderBy(d => d.Device!.Name).ThenBy(d => d.Number).ToListAsync(ct))
            .Select(d => (d, d.Device!.Shown())).ToList();
        f.Users = await db.Users.AsNoTracking().Where(u => u.Status == UserStatus.Active || f.UserIds.Contains(u.Id)).OrderBy(u => u.Name).ToListAsync(ct);
        return f;
    }

    // ---------- time zones and holidays ----------

    [HttpGet("schedule")]
    public async Task<IActionResult> Schedule(CancellationToken ct)
    {
        await rules.EnsureDefaultsAsync(ct);
        return View(new AccessScheduleViewModel
        {
            Zones = await db.AccessTimeZones.AsNoTracking().OrderBy(z => z.Id).ToListAsync(ct),
            GroupsByZone = await db.AccessGroups.GroupBy(g => g.TimeZoneId).Select(x => new { x.Key, Count = x.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct),
            Holidays = await db.AccessHolidays.AsNoTracking().OrderBy(h => h.Date).ToListAsync(ct)
        });
    }

    [HttpGet("schedule/zones/new"), Authorize(Policy = "Manage")]
    public IActionResult NewZone() => View("TimeZoneEdit", new AccessTimeZoneForm
    {
        From = ["", "08:00", "08:00", "08:00", "08:00", "08:00", ""],
        To = ["", "17:00", "17:00", "17:00", "17:00", "17:00", ""]
    });

    [HttpGet("schedule/zones/{id:int}"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> EditZone(int id, CancellationToken ct)
    {
        var z = await db.AccessTimeZones.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (z is null) return NotFound();
        var days = AccessRuleService.ParseDays(z.Days);
        return View("TimeZoneEdit", new AccessTimeZoneForm
        {
            Id = z.Id, Name = z.Name, NameAr = z.NameAr, HolidaysApply = z.HolidaysApply,
            From = days.Select(d => d.From).ToArray(), To = days.Select(d => d.To).ToArray()
        });
    }

    [HttpPost("schedule/zones/save"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> SaveZone(AccessTimeZoneForm form, CancellationToken ct)
    {
        var days = new List<string>();
        for (var i = 0; i < 7; i++)
        {
            var from = form.From.ElementAtOrDefault(i)?.Trim() ?? "";
            var to = form.To.ElementAtOrDefault(i)?.Trim() ?? "";
            if (from.Length == 0 && to.Length == 0) { days.Add(""); continue; }
            if (!TimeOnly.TryParse(from, out var f) || !TimeOnly.TryParse(to, out var t) || t <= f)
            {
                ModelState.AddModelError("", T("{0}: enter a start and an end time (end after start), or leave both empty for no access.", AccessDisplay.Day(i)));
                continue;
            }
            days.Add($"{f:HH\\:mm}-{t:HH\\:mm}");
        }
        if (form.Id is null && await db.AccessTimeZones.CountAsync(ct) >= 50) ModelState.AddModelError("", T("Devices hold up to 50 time zones."));
        if (!ModelState.IsValid) return View("TimeZoneEdit", form);

        var z = form.Id is { } id ? await db.AccessTimeZones.FirstOrDefaultAsync(x => x.Id == id, ct) : null;
        if (form.Id is not null && z is null) return NotFound();
        if (z is null)
        {
            var next = (await db.AccessTimeZones.MaxAsync(x => (int?)x.Id, ct) ?? 0) + 1;
            db.AccessTimeZones.Add(z = new AccessTimeZone { Id = next });
        }
        z.Name = form.Name.Trim();
        z.NameAr = Short(form.NameAr, 100);
        z.Days = string.Join('|', days);
        z.HolidaysApply = form.HolidaysApply;
        z.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(Me, form.Id is null ? "Time zone added" : "Time zone changed", $"ACC_TimeZones #{z.Id}", $"{z.Name}: {z.Days}", Ip(), ct);
        await SendAsync(null, T("Time zone \"{0}\" saved", z.Name), ct);
        return RedirectToAction(nameof(Schedule));
    }

    [HttpPost("schedule/zones/{id:int}/delete"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> DeleteZone(int id, CancellationToken ct)
    {
        if (await db.AccessGroups.AnyAsync(g => g.TimeZoneId == id, ct))
        {
            TempData["Error"] = T("This time zone is used by an access group. Change the group first.");
            return RedirectToAction(nameof(Schedule));
        }
        var z = await db.AccessTimeZones.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (z is null) return NotFound();
        db.AccessTimeZones.Remove(z);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(Me, "Time zone deleted", $"ACC_TimeZones #{id}", z.Name, Ip(), ct);
        await SendAsync(null, T("Time zone \"{0}\" deleted", z.Name), ct);
        return RedirectToAction(nameof(Schedule));
    }

    [HttpPost("schedule/holidays"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> AddHoliday(DateOnly date, string? name, string? nameAr, CancellationToken ct)
    {
        if (date == default || string.IsNullOrWhiteSpace(name)) TempData["Error"] = T("Enter a date and a name.");
        else if (await db.AccessHolidays.AnyAsync(h => h.Date == date, ct)) TempData["Error"] = T("{0:yyyy-MM-dd} is already a holiday.", date);
        else
        {
            var n = name.Trim();
            db.AccessHolidays.Add(new AccessHoliday { Date = date, Name = n.Length > 100 ? n[..100] : n, NameAr = Short(nameAr, 100) });
            await db.SaveChangesAsync(ct);
            await audit.WriteAsync(Me, "Holiday added", "ACC_Holidays", $"{date:yyyy-MM-dd} {n}", Ip(), ct);
            await SendAsync(null, T("Holiday {0:yyyy-MM-dd} added", date), ct);
        }
        return RedirectToAction(nameof(Schedule));
    }

    [HttpPost("schedule/holidays/{id:int}/delete"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> DeleteHoliday(int id, CancellationToken ct)
    {
        var h = await db.AccessHolidays.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (h is null) return NotFound();
        db.AccessHolidays.Remove(h);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(Me, "Holiday deleted", $"ACC_Holidays #{id}", $"{h.Date:yyyy-MM-dd} {h.Name}", Ip(), ct);
        await SendAsync(null, T("Holiday {0:yyyy-MM-dd} deleted", h.Date), ct);
        return RedirectToAction(nameof(Schedule));
    }

    // ---------- user access ----------

    /// <summary>Every user with how many doors they may open.</summary>
    [HttpGet("users")]
    public async Task<IActionResult> Users(string? q, CancellationToken ct)
    {
        await rules.EnsureDoorsAsync(ct);
        ViewData["Q"] = q;
        return View(await userAccess.SummaryAsync(q, ct));
    }

    /// <summary>One user: each door, allowed or not, through which group and when, and whether the device has it.</summary>
    [HttpGet("users/{id:long}")]
    public async Task<IActionResult> UserAccess(long id, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();
        await rules.EnsureDoorsAsync(ct);
        var groups = await db.AccessGroups.AsNoTracking().Include(g => g.TimeZone).Include(g => g.Users).OrderBy(g => g.Name).ToListAsync(ct);
        return View(new UserAccessViewModel
        {
            User = user,
            Doors = await userAccess.ForUserAsync(user, ct),
            MemberOf = groups.Where(g => g.AllUsers || g.Users.Any(x => x.UserId == id)).ToList(),
            CanJoin = groups.Where(g => !g.AllUsers && g.Users.All(x => x.UserId != id)).ToList(),
            Events = await db.AccessEvents.AsNoTracking().Where(e => e.UserPin == user.EmployeeNo)
                .OrderByDescending(e => e.TimeUtc).Take(15).ToListAsync(ct),
            DeviceNames = await db.Devices.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Shown(), ct)
        });
    }

    [HttpPost("users/{id:long}/groups"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> JoinGroup(long id, int groupId, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        var g = await db.AccessGroups.Include(x => x.Users).FirstOrDefaultAsync(x => x.Id == groupId, ct);
        if (user is null || g is null) return NotFound();
        if (!g.AllUsers && g.Users.All(x => x.UserId != id))
        {
            g.Users.Add(new AccessGroupUser { UserId = id });
            g.UpdatedUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            await audit.WriteAsync(Me, "User added to access group", $"ACC_Groups #{g.Id} {g.Name}", $"{user.EmployeeNo} {user.Name}", Ip(), ct);
            await SendAsync(null, T("{0} added to \"{1}\"", user.Name, g.Name), ct);
        }
        return Redirect($"/access/users/{id}");
    }

    [HttpPost("users/{id:long}/groups/{groupId:int}/leave"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> LeaveGroup(long id, int groupId, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        var link = await db.AccessGroupUsers.FirstOrDefaultAsync(x => x.GroupId == groupId && x.UserId == id, ct);
        var g = await db.AccessGroups.FirstOrDefaultAsync(x => x.Id == groupId, ct);
        if (user is null || g is null) return NotFound();
        if (link is not null)
        {
            db.AccessGroupUsers.Remove(link);
            await db.SaveChangesAsync(ct);
            await audit.WriteAsync(Me, "User removed from access group", $"ACC_Groups #{g.Id} {g.Name}", $"{user.EmployeeNo} {user.Name}", Ip(), ct);
            await SendAsync(null, T("{0} removed from \"{1}\"", user.Name, g.Name), ct);
        }
        else if (g.AllUsers) TempData["Error"] = T("\"{0}\" is for all active users. Change the group, or disable the user.", g.Name);
        return Redirect($"/access/users/{id}");
    }

    // ---------- events ----------

    [HttpGet("events")]
    public async Task<IActionResult> Events(long? device, bool alarms = false, string? user = null, int page = 1, CancellationToken ct = default)
    {
        const int size = 50;
        var q = db.AccessEvents.AsNoTracking();
        if (device is { } d) q = q.Where(e => e.DeviceId == d);
        if (alarms) q = q.Where(e => e.IsAlarm);
        if (!string.IsNullOrWhiteSpace(user)) q = q.Where(e => e.UserPin == user.Trim());
        var total = await q.CountAsync(ct);
        page = Math.Max(1, page);
        var items = await q.OrderByDescending(e => e.TimeUtc).ThenByDescending(e => e.Id).Skip((page - 1) * size).Take(size).ToListAsync(ct);

        var deviceIds = items.Select(e => e.DeviceId).Distinct().ToList();
        var names = await db.Devices.AsNoTracking().Where(x => deviceIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, x => x.Shown(), ct);
        var doors = await db.AccessDoors.AsNoTracking().Where(x => deviceIds.Contains(x.DeviceId)).ToListAsync(ct);
        var pins = items.Select(e => e.UserPin).Where(p => p.Length > 0).Distinct().ToList();
        var people = await db.Users.AsNoTracking().Where(u => pins.Contains(u.EmployeeNo)).ToDictionaryAsync(u => u.EmployeeNo, ct);

        return View(new AccessEventsViewModel
        {
            Items = items.Select(e => new AccessEventRow(e, names.GetValueOrDefault(e.DeviceId, $"#{e.DeviceId}"),
                doors.FirstOrDefault(x => x.DeviceId == e.DeviceId && x.Number == e.DoorNumber)?.Shown(),
                people.GetValueOrDefault(e.UserPin)?.Shown(), people.GetValueOrDefault(e.UserPin)?.Id)).ToList(),
            Devices = await db.Devices.AsNoTracking().Where(x => x.DeviceType == "Access").OrderBy(x => x.Name).ToListAsync(ct),
            Device = device, Alarms = alarms, User = user, Page = page, Total = total, PageSize = size,
            Unacknowledged = await db.AccessEvents.CountAsync(e => e.IsAlarm && e.AcknowledgedUtc == null, ct)
        });
    }

    [HttpPost("events/acknowledge")]
    public async Task<IActionResult> Acknowledge(long? id, CancellationToken ct)
    {
        var q = db.AccessEvents.Where(e => e.IsAlarm && e.AcknowledgedUtc == null);
        if (id is { } x) q = q.Where(e => e.Id == x);
        var ids = await q.Select(e => e.Id).ToListAsync(ct);
        var now = DateTime.UtcNow;
        await db.AccessEvents.Where(e => ids.Contains(e.Id))
            .ExecuteUpdateAsync(u => u.SetProperty(e => e.AcknowledgedUtc, now).SetProperty(e => e.AcknowledgedBy, Me), ct);
        // The bell notifications of these alarms are done too.
        foreach (var eid in ids) await db.Notifications.Where(n => n.Key == $"access-alarm:{eid}" && n.ResolvedUtc == null)
            .ExecuteUpdateAsync(u => u.SetProperty(n => n.ResolvedUtc, now), ct);
        TempData["Info"] = T("{0} alarm(s) acknowledged.", ids.Count);
        return Redirect(Request.Headers.Referer.ToString() is { Length: > 0 } back ? back : "/access/events?alarms=true");
    }

    // ---------- helpers ----------

    private async Task SendAsync(IReadOnlyCollection<long>? deviceIds, string what, CancellationToken ct)
    {
        await rules.MarkOutdatedAsync(ct);
        var r = await rules.SendAsync(deviceIds, Me, ct);
        TempData["Info"] = r.Devices == 0
            ? T("{0}. No approved access device to send the rules to yet.", what)
            : T("{0}. Rules queued for {1} access device(s); they get them on their next heartbeat.", what, r.Devices);
        if (r.Skipped.Count > 0) TempData["Error"] = T("Not sent to:") + " " + string.Join(", ", r.Skipped);
    }

    /// <summary>Trimmed text cut to the column length, or null when empty (Arabic names are optional).</summary>
    private static string? Short(string? s, int max)
    {
        s = s?.Trim();
        return string.IsNullOrEmpty(s) ? null : s.Length > max ? s[..max] : s;
    }

    private void Flash(string? error, string ok)
    {
        if (error is null) TempData["Info"] = ok;
        else TempData["Error"] = error;
    }
}
