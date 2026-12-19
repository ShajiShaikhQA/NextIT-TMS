using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NextIT.Adapters.ZKTeco;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Notifications;
using NextIT.Middleware.Infrastructure.Persistence;

namespace NextIT.Middleware.Infrastructure.Users;

/// <summary>A template held in an enrollment request until it is approved.</summary>
public sealed record CredentialDto(string Type, int Index, string Template);

/// <summary>
/// Users enrolled on devices (OPERLOG uploads): a new user ID becomes an enrollment request waiting for an Admin;
/// new templates of a user Bridge already knows are added to that user straight away.
/// Also approve / merge / reject.
/// </summary>
public sealed class UserEnrollmentService(MiddlewareDbContext db, NotificationService notifications, UserSecretProtector secrets, ILogger<UserEnrollmentService> log)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task HandleOperLogAsync(Device device, string body, CancellationToken ct)
    {
        var op = ZkPushProtocol.ParseOperLog(body);
        var pins = op.Users.Select(u => u.Pin).Concat(op.Templates.Select(t => t.Pin)).Distinct().ToList();
        foreach (var pin in pins)
        {
            var record = op.Users.LastOrDefault(u => u.Pin == pin);
            var templates = op.Templates.Where(t => t.Pin == pin).ToList();
            var user = await db.Users.FirstOrDefaultAsync(u => u.EmployeeNo == pin, ct);
            if (user is not null) await UpdateKnownUserAsync(device, user, templates, ct);
            else await SaveRequestAsync(device, pin, record, templates, ct);
        }
    }

    private async Task UpdateKnownUserAsync(Device device, BridgeUser user, List<ZkTemplate> templates, CancellationToken ct)
    {
        var added = await AddCredentialsAsync(user.Id, templates.Select(t => new CredentialDto(t.Type, t.Index, t.Template)), device.Id, ct);
        await MarkOnDeviceAsync(user.Id, device.Id, ct);
        await db.SaveChangesAsync(ct);
        if (added.Count > 0)
        {
            var what = string.Join(", ", added);
            log.LogInformation("Device {Serial}: {What} enrolled for user {Pin} ({Name})", device.SerialNumber, what, user.EmployeeNo, user.Name);
            await notifications.RaiseAsync("CredentialAdded", NotificationSeverity.Info, $"{what} enrolled for {user.Name}",
                $"On {device.Name}. Added to user {user.EmployeeNo}.", $"/users/{user.Id}", ct: ct);
        }
    }

    private async Task SaveRequestAsync(Device device, string pin, ZkUser? record, List<ZkTemplate> templates, CancellationToken ct)
    {
        var req = await db.EnrollmentRequests.FirstOrDefaultAsync(r => r.DeviceId == device.Id && r.Pin == pin && r.Status == EnrollmentStatus.Pending, ct);
        var isNew = req is null;
        if (req is null) db.EnrollmentRequests.Add(req = new EnrollmentRequest { DeviceId = device.Id, Pin = Cut(pin, 24)! });
        if (record is not null)
        {
            req.Name = Cut(record.Name, 100) ?? req.Name;
            req.CardNo = Cut(record.Card, 32) ?? req.CardNo;
            if (record.Password is not null) req.PasswordProtected = secrets.Protect(record.Password);
            req.Privilege = record.Privilege == ZkPushProtocol.AdminPrivilege ? "Admin" : "User";
        }
        var creds = Credentials(req);
        foreach (var t in templates)
        {
            creds.RemoveAll(c => c.Type == t.Type && c.Index == t.Index);
            creds.Add(new CredentialDto(t.Type, t.Index, t.Template));
        }
        req.CredentialsJson = JsonSerializer.Serialize(creds, Json);
        req.UpdatedUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        if (isNew)
        {
            log.LogInformation("Device {Serial}: new user {Pin} ({Name}) enrolled; waiting for approval", device.SerialNumber, pin, req.Name);
            await notifications.RaiseAsync("EnrollmentPending", NotificationSeverity.Warning,
                $"New user {req.Name ?? pin} enrolled on {device.Name}",
                $"User ID {pin}. Approve to add the user to Bridge.", $"/users/enrollments/{req.Id}", $"enrollment:{req.Id}", device.Id, ct);
        }
    }

    /// <summary>Creates a Bridge user from the request. Returns the new user, or null when the user ID is already taken.</summary>
    public async Task<BridgeUser?> ApproveAsync(EnrollmentRequest req, string name, string? department, string by, CancellationToken ct)
    {
        if (await db.Users.AnyAsync(u => u.EmployeeNo == req.Pin, ct)) return null;
        var user = new BridgeUser
        {
            EmployeeNo = req.Pin, Name = name, Department = department, CardNo = req.CardNo, PasswordProtected = req.PasswordProtected,
            Privilege = req.Privilege, Source = UserSource.Device, CreatedBy = by
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(ct);
        await AddCredentialsAsync(user.Id, Credentials(req), req.DeviceId, ct);
        await MarkOnDeviceAsync(user.Id, req.DeviceId, ct);
        Close(req, EnrollmentStatus.Approved, user.Id, by);
        await db.SaveChangesAsync(ct);
        await notifications.ResolveAsync($"enrollment:{req.Id}", ct);
        log.LogInformation("Enrollment #{Id}: user {Pin} ({Name}) approved by {By}", req.Id, user.EmployeeNo, user.Name, by);
        return user;
    }

    /// <summary>Adds the request's templates to an existing user.</summary>
    public async Task MergeAsync(EnrollmentRequest req, BridgeUser user, string by, CancellationToken ct)
    {
        await AddCredentialsAsync(user.Id, Credentials(req), req.DeviceId, ct);
        await MarkOnDeviceAsync(user.Id, req.DeviceId, ct);
        Close(req, EnrollmentStatus.Merged, user.Id, by);
        await db.SaveChangesAsync(ct);
        await notifications.ResolveAsync($"enrollment:{req.Id}", ct);
        log.LogInformation("Enrollment #{Id}: merged into user {Pin} by {By}", req.Id, user.EmployeeNo, by);
    }

    /// <summary>Rejects the request; optionally asks the device to delete the user.</summary>
    public async Task RejectAsync(EnrollmentRequest req, bool deleteFromDevice, string by, CancellationToken ct)
    {
        Close(req, EnrollmentStatus.Rejected, null, by);
        if (deleteFromDevice)
            db.DeviceCommands.Add(new DeviceCommand { DeviceId = req.DeviceId, Command = ZkPushProtocol.DeleteUserCommand(req.Pin), CreatedBy = by });
        await db.SaveChangesAsync(ct);
        await notifications.ResolveAsync($"enrollment:{req.Id}", ct);
        log.LogInformation("Enrollment #{Id}: user {Pin} rejected by {By} (delete from device: {Delete})", req.Id, req.Pin, by, deleteFromDevice);
    }

    public static List<CredentialDto> Credentials(EnrollmentRequest req)
    {
        try { return JsonSerializer.Deserialize<List<CredentialDto>>(req.CredentialsJson, Json) ?? []; }
        catch (JsonException) { return []; }
    }

    /// <summary>Adds or replaces templates; returns a short description of each one added, e.g. "Finger 6".</summary>
    private async Task<List<string>> AddCredentialsAsync(long userId, IEnumerable<CredentialDto> creds, long? deviceId, CancellationToken ct)
    {
        var existing = await db.UserCredentials.Where(c => c.UserId == userId).ToListAsync(ct);
        var added = new List<string>();
        foreach (var c in creds)
        {
            var row = existing.FirstOrDefault(x => x.Type == c.Type && x.Index == c.Index);
            if (row is null)
            {
                db.UserCredentials.Add(row = new UserCredential { UserId = userId, Type = c.Type, Index = c.Index });
                existing.Add(row);
                added.Add(c.Type == "Finger" ? $"Finger {c.Index}" : c.Type);
            }
            else if (row.Template == c.Template) continue;
            row.Template = c.Template;
            row.SourceDeviceId = deviceId;
            row.EnrolledUtc = DateTime.UtcNow;
        }
        return added;
    }

    private async Task MarkOnDeviceAsync(long userId, long deviceId, CancellationToken ct)
    {
        var sync = await db.UserDeviceSyncs.FirstOrDefaultAsync(s => s.UserId == userId && s.DeviceId == deviceId, ct);
        if (sync is null) db.UserDeviceSyncs.Add(sync = new UserDeviceSync { UserId = userId, DeviceId = deviceId });
        sync.State = UserSyncState.Confirmed;
        sync.LastError = null;
        sync.UpdatedUtc = DateTime.UtcNow;
    }

    private static void Close(EnrollmentRequest req, EnrollmentStatus status, long? userId, string by)
    {
        req.Status = status;
        req.LinkedUserId = userId;
        req.ReviewedBy = by;
        req.ReviewedUtc = DateTime.UtcNow;
        req.UpdatedUtc = DateTime.UtcNow;
    }

    private static string? Cut(string? s, int max) => s is null ? null : s.Length <= max ? s : s[..max];
}
