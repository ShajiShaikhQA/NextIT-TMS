using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Notifications;
using NextIT.Middleware.Infrastructure.Persistence;
using NextIT.Middleware.Web.Models;

namespace NextIT.Middleware.Web.Controllers;

/// <summary>The bell icon (polled every 20 seconds) and the Notifications page.</summary>
[Route("notifications")]
public sealed class NotificationsController(NotificationService notifications, MiddlewareDbContext db) : Controller
{
    private const int PageSize = 30;

    [HttpGet("")]
    public async Task<IActionResult> Index(bool unread = false, int page = 1, CancellationToken ct = default)
    {
        var (items, total) = await notifications.ListAsync(User.Identity!.Name!, unread, page, PageSize, ct);
        return View(new NotificationListViewModel { UnreadOnly = unread, Page = Math.Max(1, page), PageSize = PageSize, Total = total, Items = items });
    }

    [HttpGet("summary")]
    public async Task<IActionResult> Summary(CancellationToken ct)
    {
        var user = User.Identity!.Name!;
        var (items, _) = await notifications.ListAsync(user, unreadOnly: false, 1, 8, ct);
        return Json(new
        {
            unread = await notifications.UnreadCountAsync(user, ct),
            pendingDevices = await db.Devices.CountAsync(d => d.Status == DeviceStatus.Pending, ct),
            pendingEnrollments = await db.EnrollmentRequests.CountAsync(r => r.Status == EnrollmentStatus.Pending, ct),
            accessAlarms = await db.AccessEvents.CountAsync(e => e.IsAlarm && e.AcknowledgedUtc == null, ct),
            items = items.Select(n => new
            {
                n.Id, n.Title, n.Message, severity = n.Severity.ToString().ToLowerInvariant(),
                created = DateTime.SpecifyKind(n.CreatedUtc, DateTimeKind.Utc), resolved = n.ResolvedUtc is not null, read = n.IsRead
            })
        });
    }

    /// <summary>Marks the notification read and opens its page.</summary>
    [HttpGet("{id:long}/open")]
    public async Task<IActionResult> Open(long id, CancellationToken ct)
    {
        var link = await notifications.MarkReadAsync(id, User.Identity!.Name!, ct);
        return LocalRedirect(link is not null && Url.IsLocalUrl(link) ? link : "/notifications");
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> ReadAll(string? returnUrl, CancellationToken ct)
    {
        await notifications.MarkAllReadAsync(User.Identity!.Name!, ct);
        return LocalRedirect(returnUrl is not null && Url.IsLocalUrl(returnUrl) ? returnUrl : "/notifications");
    }
}
