using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Persistence;
using NextIT.Middleware.Infrastructure.Security;
using NextIT.Middleware.Infrastructure.Users;
using NextIT.Middleware.Web.Models;

using NextIT.Middleware.Web.Localization;
using static NextIT.Middleware.Web.Localization.Texts;

namespace NextIT.Middleware.Web.Controllers;

/// <summary>Users → Enrollment requests: users enrolled on a device, waiting for an Admin to approve, merge or reject.</summary>
[Route("users/enrollments")]
public sealed class EnrollmentsController(MiddlewareDbContext db, UserEnrollmentService enrollments, AuditService audit, NextIT.Middleware.Infrastructure.Access.AccessRuleService accessRules) : Controller
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? status, CancellationToken ct)
    {
        status = (status ?? "pending").ToLowerInvariant();
        var q = db.EnrollmentRequests.AsNoTracking().Include(r => r.Device).AsQueryable();
        if (status == "pending") q = q.Where(r => r.Status == EnrollmentStatus.Pending);
        else if (status == "done") q = q.Where(r => r.Status != EnrollmentStatus.Pending);
        var list = await q.OrderByDescending(r => r.CreatedUtc).Take(300).ToListAsync(ct);
        return View(new EnrollmentListViewModel
        {
            Status = status,
            Items = list.Select(r => new EnrollmentRow(r, r.Device?.Shown() ?? $"#{r.DeviceId}", UserEnrollmentService.Credentials(r).Count)).ToList()
        });
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> Detail(long id, CancellationToken ct)
    {
        var req = await db.EnrollmentRequests.AsNoTracking().Include(r => r.Device).FirstOrDefaultAsync(r => r.Id == id, ct);
        if (req is null) return NotFound();
        var punches = await db.DevicePunches.AsNoTracking().Where(p => p.UserPin == req.Pin).OrderByDescending(p => p.PunchUtc).Take(25).ToListAsync(ct);
        var names = await db.Devices.AsNoTracking().ToDictionaryAsync(d => d.Id, d => d.Shown(), ct);
        return View(new EnrollmentDetailViewModel
        {
            Request = req,
            Device = req.Device!,
            Credentials = UserEnrollmentService.Credentials(req),
            ExistingUser = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.EmployeeNo == req.Pin, ct),
            LinkedUser = req.LinkedUserId is { } uid ? await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == uid, ct) : null,
            Punches = punches.Select(p => new PunchRow(p, names.GetValueOrDefault(p.DeviceId, $"#{p.DeviceId}"), null)).ToList()
        });
    }

    [HttpPost("{id:long}/approve"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> Approve(long id, string? name, string? department, CancellationToken ct)
    {
        var req = await db.EnrollmentRequests.FirstOrDefaultAsync(r => r.Id == id && r.Status == EnrollmentStatus.Pending, ct);
        if (req is null) return RedirectToAction(nameof(Detail), new { id });
        var finalName = string.IsNullOrWhiteSpace(name) ? req.Name ?? req.Pin : name.Trim();
        var user = await enrollments.ApproveAsync(req, finalName.Length > 100 ? finalName[..100] : finalName,
            string.IsNullOrWhiteSpace(department) ? null : department.Trim(), User.Identity!.Name!, ct);
        if (user is null)
        {
            TempData["Error"] = T("User ID {0} already belongs to a Bridge user. Use \"Merge into existing user\".", req.Pin);
            return RedirectToAction(nameof(Detail), new { id });
        }
        await audit.WriteAsync(User.Identity!.Name!, "Enrollment approved", $"USR_EnrollmentRequests #{id}", $"user {user.EmployeeNo} {user.Name}", Ip(), ct);
        await accessRules.UsersChangedAsync(User.Identity!.Name!, ct);
        TempData["Info"] = T("{0} approved. To copy the user to other devices, tick them below and press \"Push to selected devices\".", user.Name);
        return RedirectToAction("Detail", "Users", new { id = user.Id });
    }

    [HttpPost("{id:long}/merge"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> Merge(long id, CancellationToken ct)
    {
        var req = await db.EnrollmentRequests.FirstOrDefaultAsync(r => r.Id == id && r.Status == EnrollmentStatus.Pending, ct);
        if (req is null) return RedirectToAction(nameof(Detail), new { id });
        var user = await db.Users.FirstOrDefaultAsync(u => u.EmployeeNo == req.Pin, ct);
        if (user is null) { TempData["Error"] = T("There is no Bridge user with this user ID."); return RedirectToAction(nameof(Detail), new { id }); }
        await enrollments.MergeAsync(req, user, User.Identity!.Name!, ct);
        await audit.WriteAsync(User.Identity!.Name!, "Enrollment merged", $"USR_EnrollmentRequests #{id}", $"into user {user.EmployeeNo}", Ip(), ct);
        await accessRules.UsersChangedAsync(User.Identity!.Name!, ct);
        TempData["Info"] = T("The enrolled templates were added to {0}.", user.Name);
        return RedirectToAction("Detail", "Users", new { id = user.Id });
    }

    [HttpPost("{id:long}/reject"), Authorize(Policy = "Manage")]
    public async Task<IActionResult> Reject(long id, bool deleteFromDevice, CancellationToken ct)
    {
        var req = await db.EnrollmentRequests.FirstOrDefaultAsync(r => r.Id == id && r.Status == EnrollmentStatus.Pending, ct);
        if (req is null) return RedirectToAction(nameof(Detail), new { id });
        await enrollments.RejectAsync(req, deleteFromDevice, User.Identity!.Name!, ct);
        await audit.WriteAsync(User.Identity!.Name!, "Enrollment rejected", $"USR_EnrollmentRequests #{id}", $"user ID {req.Pin}; delete from device: {deleteFromDevice}", Ip(), ct);
        TempData["Info"] = deleteFromDevice ? T("Rejected. The device is asked to delete the user.") : T("Rejected.");
        return RedirectToAction(nameof(Index));
    }

    private string? Ip() => HttpContext.Connection.RemoteIpAddress?.ToString();
}
