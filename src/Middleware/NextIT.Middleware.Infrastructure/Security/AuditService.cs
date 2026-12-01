using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Persistence;

namespace NextIT.Middleware.Infrastructure.Security;

/// <summary>Writes the audit log (who did what).</summary>
public sealed class AuditService(MiddlewareDbContext db)
{
    public async Task WriteAsync(string userName, string action, string? target = null, string? details = null, string? ip = null, CancellationToken ct = default)
    {
        db.AuditLog.Add(new AuditEntry { UserName = userName, Action = action, Target = target, Details = details, IpAddress = ip });
        await db.SaveChangesAsync(ct);
    }
}
