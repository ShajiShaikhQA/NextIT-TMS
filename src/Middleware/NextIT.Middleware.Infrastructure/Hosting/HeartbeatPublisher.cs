using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NextIT.Middleware.Core.Configuration;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Setup;

namespace NextIT.Middleware.Infrastructure.Hosting;

/// <summary>
/// Every service (Web, Gateway, Worker) records a heartbeat in the database every 15 seconds,
/// so the dashboard can show which services are running. Waits quietly until setup is complete.
/// </summary>
public sealed class HeartbeatPublisher(string serviceName, IDatabaseSettingsStore store, DatabaseSetupService setup, ILogger<HeartbeatPublisher> log)
    : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var started = DateTime.UtcNow;
        var version = Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
        var key = $"{serviceName}@{Environment.MachineName}";
        var warned = false;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (await setup.IsDatabaseReadyAsync(ct))
                {
                    await using var db = DatabaseSetupService.CreateContext(store.GetConnectionString()!);
                    var hb = await db.ServiceHeartbeats.FirstOrDefaultAsync(x => x.ServiceKey == key, ct);
                    if (hb is null)
                    {
                        hb = new ServiceHeartbeat { ServiceKey = key, ServiceName = serviceName, MachineName = Environment.MachineName };
                        db.ServiceHeartbeats.Add(hb);
                    }
                    hb.Version = version.Split('+')[0];
                    hb.StartedUtc = started;
                    hb.LastSeenUtc = DateTime.UtcNow;
                    await db.SaveChangesAsync(ct);
                    warned = false;
                }
                else if (!warned)
                {
                    log.LogInformation("{Service}: waiting for the Setup wizard (database not configured yet)", serviceName);
                    warned = true;
                }
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                log.LogWarning(ex, "{Service}: heartbeat failed", serviceName);
            }

            try { await Task.Delay(Interval, ct); } catch (OperationCanceledException) { }
        }
    }
}
