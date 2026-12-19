using Microsoft.EntityFrameworkCore;
using NextIT.Adapters.ZKTeco;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Persistence;

namespace NextIT.Middleware.Infrastructure.Users;

public sealed record SyncQueueResult(int Queued, List<string> Skipped);

/// <summary>
/// Copies users to devices and removes them, by queuing device commands (sent on each device's next heartbeat).
/// USR_DeviceSync follows each device: Waiting → Sent → Confirmed / Failed (or Removing → Removed).
/// </summary>
public sealed class UserSyncService(MiddlewareDbContext db, UserSecretProtector secrets)
{
    public async Task<SyncQueueResult> PushAsync(BridgeUser user, IReadOnlyCollection<long> deviceIds, string by, CancellationToken ct)
    {
        var devices = await db.Devices.Where(d => deviceIds.Contains(d.Id)).ToListAsync(ct);
        var creds = await db.UserCredentials.AsNoTracking().Where(c => c.UserId == user.Id).ToListAsync(ct);
        var zk = new ZkUser(user.EmployeeNo, user.Name, user.Privilege == "Admin" ? ZkPushProtocol.AdminPrivilege : 0,
            secrets.Unprotect(user.PasswordProtected), user.CardNo);
        var skipped = new List<string>();
        var queued = 0;
        foreach (var d in devices)
        {
            if (d.Status != DeviceStatus.Approved) { skipped.Add($"{d.Name} (not approved)"); continue; }
            if (IsPull(d)) { skipped.Add($"{d.Name} (Pull device: Bridge can't reach it yet; set the device to Push)"); continue; }
            var commands = new List<DeviceCommand> { new() { DeviceId = d.Id, Command = ZkPushProtocol.UserCommand(zk), CreatedBy = by } };
            // Templates only work on devices that read the same format.
            foreach (var c in creds.Where(c => string.Equals(c.Format, d.Vendor, StringComparison.OrdinalIgnoreCase)))
                commands.Add(new DeviceCommand { DeviceId = d.Id, Command = ZkPushProtocol.TemplateCommand(new ZkTemplate(user.EmployeeNo, c.Type, c.Index, c.Template)), CreatedBy = by });
            db.DeviceCommands.AddRange(commands);
            await db.SaveChangesAsync(ct);
            await SetStateAsync(user.Id, d.Id, UserSyncState.Waiting, commands[^1].Id, ct);
            queued++;
        }
        await db.SaveChangesAsync(ct);
        return new SyncQueueResult(queued, skipped);
    }

    public async Task<SyncQueueResult> RemoveAsync(BridgeUser user, IReadOnlyCollection<long> deviceIds, string by, CancellationToken ct)
    {
        var devices = await db.Devices.Where(d => deviceIds.Contains(d.Id)).ToListAsync(ct);
        var skipped = new List<string>();
        var queued = 0;
        foreach (var d in devices)
        {
            if (d.Status != DeviceStatus.Approved) { skipped.Add($"{d.Name} (not approved)"); continue; }
            if (IsPull(d)) { skipped.Add($"{d.Name} (Pull device: Bridge can't reach it yet; set the device to Push)"); continue; }
            var cmd = new DeviceCommand { DeviceId = d.Id, Command = ZkPushProtocol.DeleteUserCommand(user.EmployeeNo), CreatedBy = by };
            db.DeviceCommands.Add(cmd);
            await db.SaveChangesAsync(ct);
            await SetStateAsync(user.Id, d.Id, UserSyncState.Removing, cmd.Id, ct);
            queued++;
        }
        await db.SaveChangesAsync(ct);
        return new SyncQueueResult(queued, skipped);
    }

    /// <summary>Bridge does not poll Pull devices yet, so commands for them would wait forever.</summary>
    public static bool IsPull(Device d) => string.Equals(d.Protocol, "Pull", StringComparison.OrdinalIgnoreCase);

    private async Task SetStateAsync(long userId, long deviceId, UserSyncState state, long commandId, CancellationToken ct)
    {
        var sync = await db.UserDeviceSyncs.FirstOrDefaultAsync(s => s.UserId == userId && s.DeviceId == deviceId, ct);
        if (sync is null) db.UserDeviceSyncs.Add(sync = new UserDeviceSync { UserId = userId, DeviceId = deviceId });
        sync.State = state;
        sync.LastCommandId = commandId;
        sync.LastError = null;
        sync.UpdatedUtc = DateTime.UtcNow;
    }

    /// <summary>Called when commands were handed to a device: waiting copies become "sent".</summary>
    public static Task MarkSentAsync(MiddlewareDbContext db, IReadOnlyCollection<long> commandIds, CancellationToken ct) =>
        db.UserDeviceSyncs.Where(s => s.LastCommandId != null && commandIds.Contains(s.LastCommandId.Value) && s.State == UserSyncState.Waiting)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.State, UserSyncState.Sent).SetProperty(s => s.UpdatedUtc, DateTime.UtcNow), ct);

    /// <summary>Called with a command result: the copy or removal it decides is confirmed or failed.</summary>
    public static async Task ApplyResultAsync(MiddlewareDbContext db, DeviceCommand cmd, CancellationToken ct)
    {
        var sync = await db.UserDeviceSyncs.FirstOrDefaultAsync(s => s.LastCommandId == cmd.Id, ct);
        if (sync is null) return;
        if (cmd.Status == CommandStatus.Succeeded)
        {
            sync.State = sync.State == UserSyncState.Removing ? UserSyncState.Removed : UserSyncState.Confirmed;
            sync.LastError = null;
        }
        else
        {
            sync.State = UserSyncState.Failed;
            sync.LastError = cmd.Result is { Length: > 500 } r ? r[..500] : cmd.Result;
        }
        sync.UpdatedUtc = DateTime.UtcNow;
    }
}
