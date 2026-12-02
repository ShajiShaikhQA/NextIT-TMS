using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using NextIT.Middleware.Core.Configuration;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Setup;
using Serilog.Debugging;

namespace NextIT.Middleware.Infrastructure.Logging;

/// <summary>
/// Writes queued log entries to mw.sys_logs / mw.sys_errorLogs in batches every 2 seconds.
/// The Worker also removes old entries once a day (sys_logs after 90 days, resolved errors after 365 days).
/// </summary>
public sealed class DbLogWriter(DbLogSink sink, IDatabaseSettingsStore store, DatabaseSetupService setup) : BackgroundService
{
    private const int BatchSize = 500;
    private DateTime _readyCheckedUtc = DateTime.MinValue;
    private bool _ready;
    private DateTime _lastPurgeUtc = DateTime.MinValue;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
                await FlushAsync(stoppingToken);
        }
        catch (OperationCanceledException) { /* stopping */ }

        await FlushAsync(CancellationToken.None); // last entries on shutdown
    }

    private async Task FlushAsync(CancellationToken ct)
    {
        var batch = new List<object>(BatchSize);
        while (batch.Count < BatchSize && sink.Reader.TryRead(out var item)) batch.Add(item);
        if (batch.Count == 0 && !NeedsPurge()) return;

        try
        {
            var cs = store.GetConnectionString();
            if (cs is null || !await IsReadyAsync(ct)) return; // not set up yet: the entries are in the log files

            await using var db = DatabaseSetupService.CreateContext(cs);
            if (batch.Count > 0)
            {
                db.SysLogs.AddRange(batch.OfType<SysLog>());
                db.SysErrorLogs.AddRange(batch.OfType<SysErrorLog>());
                await db.SaveChangesAsync(ct);
            }

            if (NeedsPurge())
            {
                _lastPurgeUtc = DateTime.UtcNow;
                var logsBefore = DateTime.UtcNow.AddDays(-90);
                var errorsBefore = DateTime.UtcNow.AddDays(-365);
                await db.SysLogs.Where(x => x.TimestampUtc < logsBefore).ExecuteDeleteAsync(ct);
                await db.SysErrorLogs.Where(x => x.IsResolved && x.TimestampUtc < errorsBefore).ExecuteDeleteAsync(ct);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Never log through Serilog here (it would loop). The entries are still in the log files.
            _ready = false;
            SelfLog.WriteLine("Writing logs to the database failed: {0}", ex.Message);
        }
    }

    private bool NeedsPurge() => sink.Service == "Worker" && DateTime.UtcNow - _lastPurgeUtc > TimeSpan.FromHours(24);

    private async Task<bool> IsReadyAsync(CancellationToken ct)
    {
        if (_ready) return true;
        if (DateTime.UtcNow - _readyCheckedUtc < TimeSpan.FromSeconds(30)) return false;
        _readyCheckedUtc = DateTime.UtcNow;
        _ready = await setup.IsDatabaseReadyAsync(ct);
        return _ready;
    }
}
