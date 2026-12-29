using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Infrastructure.Persistence;
using NextIT.Middleware.Infrastructure.Security;
using NextIT.Middleware.Web.Models;

using static NextIT.Middleware.Web.Localization.Texts;

namespace NextIT.Middleware.Web.Controllers;

/// <summary>Admin pages for mw.SYS_ErrorLogs (review / resolve) and mw.SYS_Logs (read only).</summary>
[Authorize(Policy = "Admin")]
[Route("monitoring")]
public sealed class MonitoringController(MiddlewareDbContext db, AuditService audit) : Controller
{
    private const int PageSize = 50;
    private static readonly string[] AllServices = ["Web", "Gateway", "Worker"];

    [HttpGet("errors")]
    public async Task<IActionResult> Errors([FromQuery] LogFilter f, CancellationToken ct)
    {
        var q = db.SysErrorLogs.AsNoTracking().AsQueryable();
        if (f.Status == "open") q = q.Where(x => !x.IsResolved);
        else if (f.Status == "resolved") q = q.Where(x => x.IsResolved);
        if (!string.IsNullOrEmpty(f.Service)) q = q.Where(x => x.Service == f.Service);
        if (f.From is { } from) q = q.Where(x => x.TimestampUtc >= from.ToUniversalTime());
        if (f.To is { } to) q = q.Where(x => x.TimestampUtc < to.AddDays(1).ToUniversalTime());
        if (!string.IsNullOrWhiteSpace(f.Q))
            q = q.Where(x => x.Message.Contains(f.Q) || (x.ExceptionMessage != null && x.ExceptionMessage.Contains(f.Q)) || (x.Source != null && x.Source.Contains(f.Q)));

        f.Page = Math.Max(1, f.Page);
        var vm = new ErrorLogListViewModel
        {
            Filter = f,
            PageSize = PageSize,
            Total = await q.CountAsync(ct),
            OpenCount = await db.SysErrorLogs.CountAsync(x => !x.IsResolved, ct),
            Items = await q.OrderByDescending(x => x.TimestampUtc).ThenByDescending(x => x.Id).Skip((f.Page - 1) * PageSize).Take(PageSize).ToListAsync(ct),
            Services = [.. AllServices]
        };
        return View(vm);
    }

    [HttpGet("errors/{id:long}")]
    public async Task<IActionResult> Error(long id, CancellationToken ct)
    {
        var e = await db.SysErrorLogs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        return e is null ? NotFound() : View(e);
    }

    [HttpPost("errors/{id:long}/resolve")]
    public async Task<IActionResult> Resolve(long id, string? note, CancellationToken ct)
    {
        var e = await db.SysErrorLogs.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null) return NotFound();
        e.IsResolved = true;
        e.ResolvedUtc = DateTime.UtcNow;
        e.ResolvedBy = User.Identity!.Name;
        e.ResolutionNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim()[..Math.Min(note.Trim().Length, 1000)];
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(User.Identity!.Name!, "Error resolved", $"SYS_ErrorLogs #{id}", e.ResolutionNote, HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        TempData["Info"] = T("Error #{0} marked as resolved.", id);
        return RedirectToAction(nameof(Errors));
    }

    [HttpPost("errors/{id:long}/reopen")]
    public async Task<IActionResult> Reopen(long id, CancellationToken ct)
    {
        var e = await db.SysErrorLogs.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (e is null) return NotFound();
        e.IsResolved = false;
        e.ResolvedUtc = null;
        e.ResolvedBy = null;
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync(User.Identity!.Name!, "Error reopened", $"SYS_ErrorLogs #{id}", ip: HttpContext.Connection.RemoteIpAddress?.ToString(), ct: ct);
        return RedirectToAction(nameof(Error), new { id });
    }

    /// <summary>Resolve every open error that matches the current filter.</summary>
    [HttpPost("errors/resolve-filtered")]
    public async Task<IActionResult> ResolveFiltered([FromForm] LogFilter f, CancellationToken ct)
    {
        var q = db.SysErrorLogs.Where(x => !x.IsResolved);
        if (!string.IsNullOrEmpty(f.Service)) q = q.Where(x => x.Service == f.Service);
        if (f.From is { } from) q = q.Where(x => x.TimestampUtc >= from.ToUniversalTime());
        if (f.To is { } to) q = q.Where(x => x.TimestampUtc < to.AddDays(1).ToUniversalTime());
        if (!string.IsNullOrWhiteSpace(f.Q))
            q = q.Where(x => x.Message.Contains(f.Q) || (x.ExceptionMessage != null && x.ExceptionMessage.Contains(f.Q)) || (x.Source != null && x.Source.Contains(f.Q)));

        var user = User.Identity!.Name;
        var now = DateTime.UtcNow;
        var count = await q.ExecuteUpdateAsync(s => s
            .SetProperty(x => x.IsResolved, true)
            .SetProperty(x => x.ResolvedUtc, now)
            .SetProperty(x => x.ResolvedBy, user), ct);
        await audit.WriteAsync(user!, "Errors resolved (bulk)", "SYS_ErrorLogs", $"{count} entries", HttpContext.Connection.RemoteIpAddress?.ToString(), ct);
        TempData["Info"] = T("{0} error(s) marked as resolved.", count);
        return RedirectToAction(nameof(Errors), new { f.Service, f.From, f.To, f.Q });
    }

    [HttpGet("logs")]
    public async Task<IActionResult> Logs([FromQuery] LogFilter f, CancellationToken ct)
    {
        var q = db.SysLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrEmpty(f.Service)) q = q.Where(x => x.Service == f.Service);
        if (!string.IsNullOrEmpty(f.Level)) q = q.Where(x => x.Level == f.Level);
        if (f.From is { } from) q = q.Where(x => x.TimestampUtc >= from.ToUniversalTime());
        if (f.To is { } to) q = q.Where(x => x.TimestampUtc < to.AddDays(1).ToUniversalTime());
        if (!string.IsNullOrWhiteSpace(f.Q)) q = q.Where(x => x.Message.Contains(f.Q) || (x.Source != null && x.Source.Contains(f.Q)));

        f.Page = Math.Max(1, f.Page);
        return View(new SystemLogListViewModel
        {
            Filter = f,
            PageSize = PageSize,
            Total = await q.CountAsync(ct),
            Items = await q.OrderByDescending(x => x.TimestampUtc).ThenByDescending(x => x.Id).Skip((f.Page - 1) * PageSize).Take(PageSize).ToListAsync(ct),
            Services = [.. AllServices]
        });
    }
}
