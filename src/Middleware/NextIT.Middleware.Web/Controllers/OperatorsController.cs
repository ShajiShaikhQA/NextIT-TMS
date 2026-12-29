using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Persistence;
using NextIT.Middleware.Infrastructure.Security;
using NextIT.Middleware.Web.Models;

using static NextIT.Middleware.Web.Localization.Texts;

namespace NextIT.Middleware.Web.Controllers;

/// <summary>
/// Settings → Operators: the people who sign in to Bridge (security users, like SecurityUsers in ASIS Agent).
/// Admins add, change, deactivate and reset passwords. There is always at least one active Admin,
/// and nobody can deactivate or demote their own account.
/// </summary>
[Authorize(Policy = "Admin")]
[Route("configuration/operators")]
public sealed class OperatorsController(MiddlewareDbContext db, AuditService audit) : Controller
{
    private string Me => User.Identity!.Name!;
    private string? Ip() => HttpContext.Connection.RemoteIpAddress?.ToString();

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, string status = "all", CancellationToken ct = default)
    {
        var list = db.AppUsers.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim();
            list = list.Where(u => u.UserName.Contains(t) || u.DisplayName.Contains(t) || (u.Email != null && u.Email.Contains(t))
                                   || (u.Phone != null && u.Phone.Contains(t)) || (u.Qid != null && u.Qid.Contains(t)));
        }
        list = status switch { "active" => list.Where(u => u.IsActive), "inactive" => list.Where(u => !u.IsActive), _ => list };
        return View(new OperatorListViewModel { Items = await list.OrderBy(u => u.DisplayName).ToListAsync(ct), Q = q, Status = status });
    }

    [HttpGet("new")]
    public IActionResult New() => View("Edit", new OperatorForm());

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var u = await db.AppUsers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (u is null) return NotFound();
        return View(new OperatorForm
        {
            Id = u.Id, UserName = u.UserName, DisplayName = u.DisplayName, DisplayNameAr = u.DisplayNameAr, Email = u.Email, Phone = u.Phone, Qid = u.Qid,
            Role = u.Role, IsActive = u.IsActive, CreatedUtc = u.CreatedUtc, CreatedBy = u.CreatedBy, UpdatedUtc = u.UpdatedUtc,
            UpdatedBy = u.UpdatedBy, LastLoginUtc = u.LastLoginUtc
        });
    }

    [HttpPost("save")]
    public async Task<IActionResult> Save(OperatorForm form, CancellationToken ct)
    {
        form.UserName = form.UserName?.Trim() ?? "";
        var isNew = form.Id is null;
        var user = isNew ? null : await db.AppUsers.FirstOrDefaultAsync(x => x.Id == form.Id, ct);
        if (!isNew && user is null) return NotFound();

        if (!Roles.All.Contains(form.Role)) ModelState.AddModelError(nameof(form.Role), T("Choose Admin or Operator."));
        if (await db.AppUsers.AnyAsync(u => u.UserName == form.UserName && u.Id != (form.Id ?? 0), ct))
            ModelState.AddModelError(nameof(form.UserName), T("This user name is already used."));
        if (isNew || !string.IsNullOrEmpty(form.Password))
        {
            if (UserService.ValidatePassword(form.Password) is { } rule) ModelState.AddModelError(nameof(form.Password), T(rule));
            else if (form.Password != form.ConfirmPassword) ModelState.AddModelError(nameof(form.ConfirmPassword), T("The two passwords are not the same."));
        }
        if (user is not null && user.UserName == Me)
        {
            if (!form.IsActive) ModelState.AddModelError(nameof(form.IsActive), T("You cannot deactivate your own account."));
            if (form.Role != Roles.Admin && user.Role == Roles.Admin) ModelState.AddModelError(nameof(form.Role), T("You cannot remove Admin from your own account."));
        }
        if (user is { Role: Roles.Admin, IsActive: true } && (form.Role != Roles.Admin || !form.IsActive)
            && !await db.AppUsers.AnyAsync(u => u.Id != user.Id && u.Role == Roles.Admin && u.IsActive, ct))
            ModelState.AddModelError(nameof(form.Role), T("Bridge needs at least one active Admin."));
        if (!ModelState.IsValid)
        {
            form.Password = form.ConfirmPassword = null;
            return View("Edit", form);
        }

        var now = DateTime.UtcNow;
        if (user is null)
        {
            db.AppUsers.Add(user = new AppUser { CreatedUtc = now, CreatedBy = Me });
        }
        else
        {
            user.UpdatedUtc = now;
            user.UpdatedBy = Me;
        }
        user.UserName = form.UserName;
        user.DisplayName = form.DisplayName.Trim();
        user.DisplayNameAr = string.IsNullOrWhiteSpace(form.DisplayNameAr) ? null : form.DisplayNameAr.Trim();
        user.Email = Blank(form.Email);
        user.Phone = Blank(form.Phone);
        user.Qid = Blank(form.Qid);
        user.Role = form.Role;
        user.IsActive = form.IsActive;
        if (!string.IsNullOrEmpty(form.Password)) UserService.SetPassword(user, form.Password);
        await db.SaveChangesAsync(ct);

        await audit.WriteAsync(Me, isNew ? "Operator added" : "Operator changed", $"SYS_AppUsers #{user.Id} {user.UserName}",
            $"{user.DisplayName}, {user.Role}, {(user.IsActive ? "active" : "inactive")}{(isNew || string.IsNullOrEmpty(form.Password) ? "" : ", password reset")}", Ip(), ct);
        TempData["Info"] = isNew ? T("{0} can now sign in as {1}.", user.DisplayName, user.UserName) : T("{0} saved.", user.DisplayName);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:int}/active")]
    public async Task<IActionResult> SetActive(int id, bool active, CancellationToken ct)
    {
        var user = await db.AppUsers.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (user is null) return NotFound();
        if (!active && user.UserName == Me) TempData["Error"] = T("You cannot deactivate your own account.");
        else if (!active && user.Role == Roles.Admin && !await db.AppUsers.AnyAsync(u => u.Id != id && u.Role == Roles.Admin && u.IsActive, ct))
            TempData["Error"] = T("Bridge needs at least one active Admin.");
        else
        {
            user.IsActive = active;
            user.UpdatedUtc = DateTime.UtcNow;
            user.UpdatedBy = Me;
            await db.SaveChangesAsync(ct);
            await audit.WriteAsync(Me, active ? "Operator activated" : "Operator deactivated", $"SYS_AppUsers #{id} {user.UserName}", ip: Ip(), ct: ct);
            TempData["Info"] = active ? T("{0} can sign in again.", user.DisplayName) : T("{0} can no longer sign in (signed out now).", user.DisplayName);
        }
        return RedirectToAction(nameof(Index));
    }

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
