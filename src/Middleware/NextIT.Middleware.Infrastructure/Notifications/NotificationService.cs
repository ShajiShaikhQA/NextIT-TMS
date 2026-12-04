using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Persistence;

namespace NextIT.Middleware.Infrastructure.Notifications;

public sealed record NotificationItem(long Id, string Type, NotificationSeverity Severity, string Title, string? Message, string? Link,
    DateTime CreatedUtc, DateTime? ResolvedUtc, bool IsRead);

/// <summary>Raises, resolves and lists notifications (NTF_Notifications / NTF_Reads).</summary>
public sealed class NotificationService(MiddlewareDbContext db)
{
    /// <summary>
    /// Adds a notification. With a <paramref name="key"/>, nothing is added while an unresolved one with the same key exists,
    /// so a situation (e.g. "device-offline:5") is reported once.
    /// </summary>
    public async Task RaiseAsync(string type, NotificationSeverity severity, string title, string? message = null, string? link = null,
        string? key = null, long? deviceId = null, CancellationToken ct = default)
    {
        if (key is not null && await db.Notifications.AnyAsync(x => x.Key == key && x.ResolvedUtc == null, ct)) return;
        db.Notifications.Add(new Notification
        {
            Type = type, Severity = severity, Title = Trim(title, 200)!, Message = Trim(message, 1000), Link = link, Key = key, DeviceId = deviceId
        });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Marks the open notification with this key as resolved (the situation ended).</summary>
    public Task<int> ResolveAsync(string key, CancellationToken ct = default) =>
        db.Notifications.Where(x => x.Key == key && x.ResolvedUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ResolvedUtc, DateTime.UtcNow), ct);

    public Task<int> UnreadCountAsync(string userName, CancellationToken ct = default) =>
        db.Notifications.CountAsync(n => !db.NotificationReads.Any(r => r.NotificationId == n.Id && r.UserName == userName), ct);

    public async Task<(List<NotificationItem> Items, int Total)> ListAsync(string userName, bool unreadOnly, int page, int pageSize, CancellationToken ct = default)
    {
        var q = db.Notifications.AsNoTracking();
        if (unreadOnly) q = q.Where(n => !db.NotificationReads.Any(r => r.NotificationId == n.Id && r.UserName == userName));
        var total = await q.CountAsync(ct);
        var items = await q.OrderByDescending(n => n.CreatedUtc).ThenByDescending(n => n.Id)
            .Skip((Math.Max(1, page) - 1) * pageSize).Take(pageSize)
            .Select(n => new NotificationItem(n.Id, n.Type, n.Severity, n.Title, n.Message, n.Link, n.CreatedUtc, n.ResolvedUtc,
                db.NotificationReads.Any(r => r.NotificationId == n.Id && r.UserName == userName)))
            .ToListAsync(ct);
        return (items, total);
    }

    public async Task<string?> MarkReadAsync(long id, string userName, CancellationToken ct = default)
    {
        var n = await db.Notifications.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (n is null) return null;
        if (!await db.NotificationReads.AnyAsync(r => r.NotificationId == id && r.UserName == userName, ct))
        {
            db.NotificationReads.Add(new NotificationRead { NotificationId = id, UserName = userName });
            await db.SaveChangesAsync(ct);
        }
        return n.Link;
    }

    public async Task<int> MarkAllReadAsync(string userName, CancellationToken ct = default)
    {
        var ids = await db.Notifications
            .Where(n => !db.NotificationReads.Any(r => r.NotificationId == n.Id && r.UserName == userName))
            .Select(n => n.Id).ToListAsync(ct);
        db.NotificationReads.AddRange(ids.Select(id => new NotificationRead { NotificationId = id, UserName = userName }));
        await db.SaveChangesAsync(ct);
        return ids.Count;
    }

    private static string? Trim(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];
}
