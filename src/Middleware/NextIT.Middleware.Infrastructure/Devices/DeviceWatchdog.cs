using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NextIT.Middleware.Core.Configuration;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Notifications;
using NextIT.Middleware.Infrastructure.Setup;

namespace NextIT.Middleware.Infrastructure.Devices;

/// <summary>
/// Gateway job, every 15 seconds: marks devices offline when they have been silent too long
/// (setting "Devices.OfflineAfterSeconds", default 60, six missed heartbeats) and notifies for approved ones;
/// marks commands failed when the device has not answered within 10 minutes.
/// </summary>
public sealed class DeviceWatchdog(IDatabaseSettingsStore store, DatabaseSetupService setup, ILogger<DeviceWatchdog> log) : BackgroundService
{
    public const string OfflineSetting = "Devices.OfflineAfterSeconds";
    public const int DefaultOfflineSeconds = 60;
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(10);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (await setup.IsDatabaseReadyAsync(ct)) await CheckAsync(ct);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                log.LogError(ex, "Device watchdog check failed");
            }
            try { await Task.Delay(Interval, ct); } catch (OperationCanceledException) { }
        }
    }

    private async Task CheckAsync(CancellationToken ct)
    {
        await using var db = DatabaseSetupService.CreateContext(store.GetConnectionString()!);
        var now = DateTime.UtcNow;

        var setting = await db.AppSettings.AsNoTracking().Where(x => x.Key == OfflineSetting).Select(x => x.Value).FirstOrDefaultAsync(ct);
        var seconds = int.TryParse(setting, out var s) && s >= 30 ? s : DefaultOfflineSeconds;
        var cutoff = now.AddSeconds(-seconds);

        var silent = await db.Devices.Where(d => d.Connection == ConnectionState.Online && d.LastSeenUtc < cutoff).ToListAsync(ct);
        if (silent.Count > 0)
        {
            foreach (var d in silent)
            {
                d.Connection = ConnectionState.Offline;
                d.OfflineSinceUtc = d.LastSeenUtc;
                db.DeviceStatusChanges.Add(new DeviceStatusChange { DeviceId = d.Id, State = ConnectionState.Offline, ChangedUtc = now });
            }
            await db.SaveChangesAsync(ct);

            var notifications = new NotificationService(db);
            foreach (var d in silent)
            {
                log.LogWarning("Device {Serial} ({Name}) went offline; last seen {LastSeen:u}", d.SerialNumber, d.Name, d.LastSeenUtc);
                if (d.Status == DeviceStatus.Approved)
                    await notifications.RaiseAsync("DeviceOffline", NotificationSeverity.Warning, $"Device {d.Name} is offline",
                        $"No contact since {d.LastSeenUtc:yyyy-MM-dd HH:mm} UTC (serial {d.SerialNumber}).", $"/devices/{d.Id}",
                        $"device-offline:{d.Id}", d.Id, ct);
            }
        }

        var timedOut = now - CommandTimeout;
        var failed = await db.DeviceCommands
            .Where(x => x.Status == CommandStatus.Sent && x.SentUtc < timedOut)
            .ExecuteUpdateAsync(u => u
                .SetProperty(x => x.Status, CommandStatus.Failed)
                .SetProperty(x => x.Result, "No answer from the device within 10 minutes")
                .SetProperty(x => x.CompletedUtc, now), ct);
        if (failed > 0)
        {
            log.LogWarning("{Count} device command(s) got no answer within 10 minutes and were marked failed", failed);
            await db.UserDeviceSyncs
                .Where(x => (x.State == UserSyncState.Sent || x.State == UserSyncState.Waiting || x.State == UserSyncState.Removing) &&
                            db.DeviceCommands.Any(c => c.Id == x.LastCommandId && c.Status == CommandStatus.Failed))
                .ExecuteUpdateAsync(u => u
                    .SetProperty(x => x.State, UserSyncState.Failed)
                    .SetProperty(x => x.LastError, "No answer from the device within 10 minutes")
                    .SetProperty(x => x.UpdatedUtc, now), ct);
        }
    }
}
