using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NextIT.Adapters.ZKTeco;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Devices;
using NextIT.Middleware.Infrastructure.Notifications;
using NextIT.Middleware.Infrastructure.Persistence;

namespace NextIT.Middleware.Infrastructure.Access;

/// <summary>Stores door events from access devices (rtlog) once each, and raises a notification for each new alarm.</summary>
public sealed class AccessEventService(MiddlewareDbContext db, NotificationService notifications, ILogger<AccessEventService> log)
{
    public async Task<(int Added, int Repeats, int Bad)> HandleRtLogAsync(Device device, long rawId, string body, CancellationToken ct)
    {
        var parsed = ZkAccessProtocol.ParseRtLog(body, out var bad);
        if (parsed.Count == 0) return (0, 0, bad);

        var min = parsed.Min(x => x.Time);
        var max = parsed.Max(x => x.Time);
        var seen = (await db.AccessEvents.AsNoTracking()
                .Where(e => e.DeviceId == device.Id && e.TimeLocal >= min && e.TimeLocal <= max)
                .Select(e => new { e.TimeLocal, e.DoorNumber, e.EventCode, e.UserPin }).ToListAsync(ct))
            .Select(e => (e.TimeLocal, e.DoorNumber, e.EventCode, e.UserPin)).ToHashSet();

        var rows = new List<AccessEvent>();
        foreach (var e in parsed)
        {
            var pin = e.Pin.Length > 32 ? e.Pin[..32] : e.Pin;
            if (!seen.Add((e.Time, e.Door, e.Event, pin))) continue;
            rows.Add(new AccessEvent
            {
                DeviceId = device.Id, RawLogId = rawId, DoorNumber = e.Door, UserPin = pin, TimeLocal = e.Time,
                TimeUtc = DeviceTime.ToUtc(e.Time, device.TimeZone), EventCode = e.Event,
                Granted = ZkAccessProtocol.Granted(e.Event), IsAlarm = ZkAccessProtocol.IsAlarm(e.Event),
                Direction = e.Direction, VerifyMode = e.Verify
            });
        }
        if (rows.Count == 0) return (0, parsed.Count, bad);

        db.AccessEvents.AddRange(rows);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // A parallel upload stored some of the same events: save one by one and skip repeats.
            db.ChangeTracker.Clear();
            var kept = new List<AccessEvent>();
            foreach (var r in rows)
            {
                db.AccessEvents.Add(r);
                try { await db.SaveChangesAsync(ct); kept.Add(r); }
                catch (DbUpdateException) { db.ChangeTracker.Clear(); }
            }
            rows = kept;
        }

        foreach (var a in rows.Where(r => r.IsAlarm))
        {
            var name = ZkAccessProtocol.EventName(a.EventCode);
            var door = await db.AccessDoors.AsNoTracking().Where(d => d.DeviceId == device.Id && d.Number == a.DoorNumber).Select(d => d.Name).FirstOrDefaultAsync(ct)
                       ?? $"{device.Name}{(a.DoorNumber > 0 ? $" door {a.DoorNumber}" : "")}";
            log.LogWarning("Access alarm on {Device}: {Alarm} at {Door}{User}", device.Name, name, door, a.UserPin.Length > 0 ? $" (user {a.UserPin})" : "");
            await notifications.RaiseAsync("AccessAlarm", NotificationSeverity.Critical, $"{name}: {door}",
                $"{a.TimeLocal:yyyy-MM-dd HH:mm:ss}{(a.UserPin.Length > 0 ? $" · user {a.UserPin}" : "")}", "/access/events?alarms=true",
                $"access-alarm:{a.Id}", device.Id, ct);
        }
        return (rows.Count, parsed.Count - rows.Count, bad);
    }
}
