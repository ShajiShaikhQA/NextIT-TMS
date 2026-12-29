using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NextIT.Adapters.ZKTeco;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Persistence;
using NextIT.Middleware.Infrastructure.Security;
using NextIT.Middleware.Infrastructure.Users;
using NextIT.Middleware.Web.Models;

using NextIT.Middleware.Web.Localization;
using static NextIT.Middleware.Web.Localization.Texts;

namespace NextIT.Middleware.Web.Controllers;

/// <summary>Users: the master list, add / edit, templates, copying users to devices, and each user's punches.</summary>
[Route("users")]
public sealed class UsersController(MiddlewareDbContext db, UserSyncService sync, UserSecretProtector secrets, AuditService audit,
    NextIT.Middleware.Infrastructure.Access.AccessRuleService accessRules, ILogger<UsersController> log) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, CancellationToken ct)
    {
        var users = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
            users = users.Where(u => u.Name.Contains(q) || u.EmployeeNo.Contains(q) || (u.Department != null && u.Department.Contains(q)) || (u.CardNo != null && u.CardNo.Contains(q)));
        var list = await users.OrderBy(u => u.Name).Take(500).ToListAsync(ct);
        var ids = list.Select(u => u.Id).ToList();
        var creds = await db.UserCredentials.AsNoTracking().Where(c => ids.Contains(c.UserId)).Select(c => new { c.UserId, c.Type }).ToListAsync(ct);
        var onDevices = await db.UserDeviceSyncs.AsNoTracking().Where(s => ids.Contains(s.UserId) && s.State == UserSyncState.Confirmed)
            .GroupBy(s => s.UserId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        return View(new UserListViewModel
        {
            Q = q,
            PendingEnrollments = await db.EnrollmentRequests.CountAsync(r => r.Status == EnrollmentStatus.Pending, ct),
            Items = list.Select(u => new UserListRow(u,
                creds.Count(c => c.UserId == u.Id && c.Type == "Finger"),
                creds.Any(c => c.UserId == u.Id && c.Type == "Face"),
                creds.Any(c => c.UserId == u.Id && c.Type == "Palm"),
                onDevices.GetValueOrDefault(u.Id))).ToList()
        });
    }

    [HttpGet("new"), Authorize(Policy = "Manage")]
    public IActionResult New() => View(new UserForm());

    [HttpPost("new"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> Create(UserForm form, CancellationToken ct)
    {
        form.EmployeeNo = form.EmployeeNo?.Trim() ?? "";
        if (await db.Users.AnyAsync(u => u.EmployeeNo == form.EmployeeNo, ct)) ModelState.AddModelError(nameof(form.EmployeeNo), T("This employee number is already used."));
        if (form.Privilege is not ("User" or "Admin")) ModelState.AddModelError(nameof(form.Privilege), T("Choose User or Admin."));
        if (!ModelState.IsValid) return View("New", form);

        var user = new BridgeUser
        {
            EmployeeNo = form.EmployeeNo, Name = form.Name.Trim(), NameAr = Blank(form.NameAr), Department = Blank(form.Department), DepartmentAr = Blank(form.DepartmentAr), CardNo = Blank(form.CardNo),
            PasswordProtected = secrets.Protect(Blank(form.Password)), Privilege = form.Privilege, Status = form.Status,
            Source = UserSource.Bridge, CreatedBy = User.Identity!.Name
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(User.Identity!.Name!, "User added", $"USR_Users #{user.Id} {user.EmployeeNo}", user.Name, Ip(), ct);
        await accessRules.UsersChangedAsync(User.Identity!.Name!, ct);
        log.LogInformation("User {EmployeeNo} ({Name}) added by {By}", user.EmployeeNo, user.Name, User.Identity!.Name);
        TempData["Info"] = T("{0} added. Tick the devices below and press \"Push to selected devices\".", user.Name);
        return RedirectToAction(nameof(Detail), new { id = user.Id });
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Detail(long id, CancellationToken ct)
    {
        var vm = await LoadAsync(id, ct);
        return vm is null ? NotFound() : View(vm);
    }

    [HttpPost("{id:long}"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> Save(long id, [Bind(Prefix = "Form")] UserForm form, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();
        ModelState.Remove("Form.EmployeeNo"); // the user ID cannot change once it is on devices
        if (!ModelState.IsValid)
        {
            var vm = (await LoadAsync(id, ct))!;
            vm.Form = form;
            return View("Detail", vm);
        }
        user.Name = form.Name.Trim();
        user.Department = Blank(form.Department);
        user.NameAr = Blank(form.NameAr);
        user.DepartmentAr = Blank(form.DepartmentAr);
        user.CardNo = Blank(form.CardNo);
        if (form.ClearPassword) user.PasswordProtected = null;
        else if (Blank(form.Password) is { } pwd) user.PasswordProtected = secrets.Protect(pwd);
        user.Privilege = form.Privilege is "Admin" ? "Admin" : "User";
        user.Status = form.Status;
        user.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(User.Identity!.Name!, "User updated", $"USR_Users #{id} {user.EmployeeNo}", user.Name, Ip(), ct);
        await accessRules.UsersChangedAsync(User.Identity!.Name!, ct);
        TempData["Info"] = T("Saved. Push the user to the devices again so they get the change.");
        return RedirectToAction(nameof(Detail), new { id });
    }

    [HttpPost("{id:long}/push"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> Push(long id, long[] deviceIds, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();
        if (deviceIds.Length == 0) { TempData["Error"] = T("Tick at least one device."); return RedirectToAction(nameof(Detail), new { id }); }
        if (user.Status == UserStatus.Disabled) { TempData["Error"] = T("The user is disabled. Enable the user first."); return RedirectToAction(nameof(Detail), new { id }); }
        var r = await sync.PushAsync(user, deviceIds, User.Identity!.Name!, ct);
        await audit.WriteAsync(User.Identity!.Name!, "User pushed to devices", $"USR_Users #{id} {user.EmployeeNo}", $"{r.Queued} device(s)", Ip(), ct);
        TempData["Info"] = T("Sending {0} to {1} device(s); each device receives it on its next heartbeat (about 10 seconds).", user.Name, r.Queued)
            + (r.Skipped.Count > 0 ? " " + T("Skipped: {0}.", string.Join(", ", r.Skipped)) : "");
        return RedirectToAction(nameof(Detail), new { id });
    }

    [HttpPost("{id:long}/remove"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> Remove(long id, long[] deviceIds, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();
        if (deviceIds.Length == 0) { TempData["Error"] = T("Tick at least one device."); return RedirectToAction(nameof(Detail), new { id }); }
        var r = await sync.RemoveAsync(user, deviceIds, User.Identity!.Name!, ct);
        await audit.WriteAsync(User.Identity!.Name!, "User removed from devices", $"USR_Users #{id} {user.EmployeeNo}", $"{r.Queued} device(s)", Ip(), ct);
        TempData["Info"] = T("Removing {0} from {1} device(s).", user.Name, r.Queued) + (r.Skipped.Count > 0 ? " " + T("Skipped: {0}.", string.Join(", ", r.Skipped)) : "");
        return RedirectToAction(nameof(Detail), new { id });
    }

    /// <summary>Deletes the user from Bridge and asks every device that has the user to delete it too.</summary>
    [HttpPost("{id:long}/delete"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> Delete(long id, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return NotFound();
        // Removed from every device Bridge can reach, not only those it knows the user is on (a device may hold the user
        // from an enrollment or an older copy); deleting a user the device doesn't have does no harm. Pull devices wait for the Pull scheduler.
        var approved = await db.Devices.Where(d => d.Status == DeviceStatus.Approved && d.Protocol != "Pull").Select(d => d.Id).ToListAsync(ct);
        db.DeviceCommands.AddRange(approved.Select(d => new DeviceCommand { DeviceId = d, Command = ZkPushProtocol.DeleteUserCommand(user.EmployeeNo), CreatedBy = User.Identity!.Name! }));
        db.Users.Remove(user);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(User.Identity!.Name!, "User deleted", $"USR_Users #{id} {user.EmployeeNo}", $"{user.Name}; removed from {approved.Count} device(s)", Ip(), ct);
        await accessRules.UsersChangedAsync(User.Identity!.Name!, ct);
        TempData["Info"] = T("{0} deleted and removed from {1} device(s).", user.Name, approved.Count);
        return RedirectToAction(nameof(Index));
    }

    private async Task<UserDetailViewModel?> LoadAsync(long id, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct);
        if (user is null) return null;
        var devices = await db.Devices.AsNoTracking().Where(d => d.Status != DeviceStatus.Blocked).OrderBy(d => d.Name).ToListAsync(ct);
        var syncs = await db.UserDeviceSyncs.AsNoTracking().Where(s => s.UserId == id).ToDictionaryAsync(s => s.DeviceId, ct);
        var names = devices.ToDictionary(d => d.Id, d => d.Shown());
        var punches = await db.DevicePunches.AsNoTracking().Where(p => p.UserPin == user.EmployeeNo)
            .OrderByDescending(p => p.PunchUtc).Take(25).ToListAsync(ct);
        return new UserDetailViewModel
        {
            User = user,
            Form = UserForm.From(user),
            Credentials = await db.UserCredentials.AsNoTracking().Where(c => c.UserId == id).OrderBy(c => c.Type).ThenBy(c => c.Index).ToListAsync(ct),
            Devices = devices.Select(d => new DeviceSyncRow(d, syncs.GetValueOrDefault(d.Id))).ToList(),
            Punches = punches.Select(p => new PunchRow(p, names.GetValueOrDefault(p.DeviceId, $"#{p.DeviceId}"), null)).ToList(),
            TotalPunches = await db.DevicePunches.CountAsync(p => p.UserPin == user.EmployeeNo, ct)
        };
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private string? Ip() => HttpContext.Connection.RemoteIpAddress?.ToString();
}
