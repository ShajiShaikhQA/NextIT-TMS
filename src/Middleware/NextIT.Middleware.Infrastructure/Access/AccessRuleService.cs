using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NextIT.Adapters.ZKTeco;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Persistence;

namespace NextIT.Middleware.Infrastructure.Access;

public sealed record AccessSendResult(int Devices, int Commands, List<string> Skipped);

/// <summary>
/// Bridge is the master of access rules (time zones, holidays, doors, access groups, anti-passback).
/// This service keeps one door row per channel of every approved Access device, turns the rules into device
/// commands (ZKTeco: timezone / holiday / userauthorize / options) and follows whether each device has them.
/// A new rule set replaces commands of an older set that were not sent yet.
/// </summary>
public sealed partial class AccessRuleService(MiddlewareDbContext db, ILogger<AccessRuleService> log)
{
    /// <summary>Doors per access panel model: inBio 160 / 260 / 460 → 1 / 2 / 4, C3-200 / C3-400 → 2 / 4; other models 1.</summary>
    public static int DoorCount(string? model)
    {
        var m = DoorCountRegex().Match(model ?? "");
        return m.Success ? Math.Clamp(int.Parse(m.Groups[1].Value), 1, 4) : 1;
    }

    [GeneratedRegex(@"(?:inBio\s*|C3-)(\d)", RegexOptions.IgnoreCase)]
    private static partial Regex DoorCountRegex();

    public static bool IsAccessDevice(Device d) => string.Equals(d.DeviceType, "Access", StringComparison.OrdinalIgnoreCase);

    public static string DoorName(Device d, int number) => DoorCount(d.Model) == 1 ? d.Name : $"{d.Name} – Door {number}";

    /// <summary>Creates, renames and removes door rows so they match the approved Access devices. Returns true if anything changed.</summary>
    public async Task<bool> EnsureDoorsAsync(CancellationToken ct)
    {
        var devices = await db.Devices.Where(d => d.Status == DeviceStatus.Approved && d.DeviceType == "Access").ToListAsync(ct);
        var doors = await db.AccessDoors.ToListAsync(ct);
        var changed = false;
        foreach (var d in devices)
        {
            var count = DoorCount(d.Model);
            for (var n = 1; n <= count; n++)
            {
                var door = doors.FirstOrDefault(x => x.DeviceId == d.Id && x.Number == n);
                if (door is null)
                {
                    db.AccessDoors.Add(new AccessDoor { DeviceId = d.Id, Number = n, Name = DoorName(d, n), UpdatedUtc = DateTime.UtcNow });
                    changed = true;
                }
                else if (!door.CustomName && door.Name != DoorName(d, n))
                {
                    door.Name = DoorName(d, n);
                    changed = true;
                }
            }
        }
        // Doors of devices that are gone, no longer Access, not approved, or have fewer doors now.
        foreach (var door in doors.Where(x => devices.FirstOrDefault(d => d.Id == x.DeviceId) is not { } d || x.Number > DoorCount(d.Model)))
        {
            db.AccessDoors.Remove(door);
            changed = true;
        }
        if (!changed) return false;
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Seeds two time zones and a national holiday the first time (no access group: nobody gets access until an Admin adds one).</summary>
    public async Task EnsureDefaultsAsync(CancellationToken ct)
    {
        if (await db.AccessTimeZones.AnyAsync(ct)) return;
        const string allDay = "00:00-23:59";
        const string office = "07:00-19:00";
        db.AccessTimeZones.Add(new AccessTimeZone { Id = 1, Name = "24/7", Days = string.Join('|', Enumerable.Repeat(allDay, 7)) });
        // Qatar work week: Sunday–Thursday.
        db.AccessTimeZones.Add(new AccessTimeZone { Id = 2, Name = "Office hours (Sun–Thu 07:00–19:00)", Days = string.Join('|', office, office, office, office, office, "", ""), HolidaysApply = true });
        if (!await db.AccessHolidays.AnyAsync(ct))
            db.AccessHolidays.Add(new AccessHoliday { Date = new DateOnly(DateTime.UtcNow.Year, 12, 18), Name = "Qatar National Day" });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// The full rule set for one device: clear the tables, then time zones, holidays, user authorizations
    /// and options (anti-passback, door times). Disabled users get nothing.
    /// </summary>
    public async Task<List<string>> BuildCommandsAsync(Device device, CancellationToken ct)
    {
        var doors = await db.AccessDoors.AsNoTracking().Where(x => x.DeviceId == device.Id).OrderBy(x => x.Number).ToListAsync(ct);
        var zones = await db.AccessTimeZones.AsNoTracking().OrderBy(x => x.Id).ToListAsync(ct);
        var holidays = await db.AccessHolidays.AsNoTracking().OrderBy(x => x.Date).ToListAsync(ct);
        var groups = await db.AccessGroups.AsNoTracking().Include(g => g.Doors).Include(g => g.Users).ToListAsync(ct);
        var activeUsers = await db.Users.AsNoTracking().Where(u => u.Status == UserStatus.Active).Select(u => new { u.Id, u.EmployeeNo }).ToListAsync(ct);
        var pinOf = activeUsers.ToDictionary(u => u.Id, u => u.EmployeeNo);

        var cmds = new List<string>
        {
            ZkAccessProtocol.ClearCommand("userauthorize"),
            ZkAccessProtocol.ClearCommand("timezone"),
            ZkAccessProtocol.ClearCommand("holiday")
        };
        cmds.AddRange(zones.Select(z => ZkAccessProtocol.TimeZoneCommand(ToZk(z))));
        cmds.AddRange(holidays.Select(h => ZkAccessProtocol.HolidayCommand(h.Date)));

        // pin → time zone → door bit mask
        var auth = new SortedDictionary<string, SortedDictionary<int, int>>(StringComparer.Ordinal);
        foreach (var g in groups)
        {
            var mask = 0;
            foreach (var d in doors.Where(d => g.AllDoors || g.Doors.Any(x => x.DoorId == d.Id))) mask |= 1 << (d.Number - 1);
            if (mask == 0) continue;
            var pins = g.AllUsers ? activeUsers.Select(u => u.EmployeeNo) : g.Users.Where(u => pinOf.ContainsKey(u.UserId)).Select(u => pinOf[u.UserId]);
            foreach (var pin in pins)
            {
                if (!auth.TryGetValue(pin, out var byZone)) auth[pin] = byZone = [];
                byZone[g.TimeZoneId] = byZone.GetValueOrDefault(g.TimeZoneId) | mask;
            }
        }
        foreach (var (pin, byZone) in auth)
            foreach (var (zone, mask) in byZone)
                cmds.Add(ZkAccessProtocol.AuthorizeCommand(pin, zone, mask));

        cmds.Add(ZkAccessProtocol.OptionsCommand(device.AntiPassback, doors.Select(d => new ZkDoorSettings(d.Number, d.UnlockSeconds, d.HeldOpenSeconds))));
        return cmds;
    }

    public static ZkTimeZone ToZk(AccessTimeZone z) => new(z.Id, ParseDays(z.Days), z.HolidaysApply);

    /// <summary>"07:00-19:00|…" → seven (from, to) pairs.</summary>
    public static List<(string From, string To)> ParseDays(string days)
    {
        var parts = (days ?? "").Split('|');
        return Enumerable.Range(0, 7).Select(i =>
        {
            var p = i < parts.Length ? parts[i].Split('-') : [];
            return p.Length == 2 ? (p[0].Trim(), p[1].Trim()) : ("", "");
        }).ToList();
    }

    /// <summary>
    /// Queues the current rules for the given access devices (all approved Access devices when null).
    /// Rule commands of an older set that were not sent yet are cancelled.
    /// </summary>
    public async Task<AccessSendResult> SendAsync(IReadOnlyCollection<long>? deviceIds, string by, CancellationToken ct)
    {
        await EnsureDoorsAsync(ct);
        var query = db.Devices.Where(d => d.DeviceType == "Access");
        if (deviceIds is not null) query = query.Where(d => deviceIds.Contains(d.Id));
        var devices = await query.ToListAsync(ct);
        var skipped = new List<string>();
        int sentTo = 0, total = 0;
        foreach (var d in devices)
        {
            if (d.Status != DeviceStatus.Approved) { skipped.Add($"{d.Name} (not approved)"); continue; }
            if (string.Equals(d.Protocol, "Pull", StringComparison.OrdinalIgnoreCase)) { skipped.Add($"{d.Name} (Pull device: Bridge can't reach it yet)"); continue; }

            var stale = await db.DeviceCommands.Where(c => c.DeviceId == d.Id && c.Status == CommandStatus.Pending).ToListAsync(ct);
            foreach (var c in stale.Where(c => ZkAccessProtocol.IsRuleCommand(c.Command)))
            {
                c.Status = CommandStatus.Cancelled;
                c.CompletedUtc = DateTime.UtcNow;
                c.Result = "Replaced by a newer rule set";
            }

            var commands = (await BuildCommandsAsync(d, ct)).Select(text => new DeviceCommand { DeviceId = d.Id, Command = text, CreatedBy = by }).ToList();
            db.DeviceCommands.AddRange(commands);
            await db.SaveChangesAsync(ct);

            var sync = await db.AccessRuleSyncs.FirstOrDefaultAsync(x => x.DeviceId == d.Id, ct);
            if (sync is null) db.AccessRuleSyncs.Add(sync = new AccessRuleSync { DeviceId = d.Id });
            sync.State = AccessRuleState.Waiting;
            sync.LastCommandId = commands[^1].Id;
            sync.CommandCount = commands.Count;
            sync.LastError = null;
            sync.UpdatedUtc = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            sentTo++;
            total += commands.Count;
        }
        log.LogInformation("Access rules queued for {Devices} device(s), {Commands} command(s), by {By}", sentTo, total, by);
        return new AccessSendResult(sentTo, total, skipped);
    }

    /// <summary>Opens a door for a few seconds.</summary>
    public async Task<string?> OpenDoorAsync(long doorId, string by, CancellationToken ct)
    {
        var door = await db.AccessDoors.Include(x => x.Device).FirstOrDefaultAsync(x => x.Id == doorId, ct);
        if (door?.Device is not { } d) return "Door not found.";
        if (d.Status != DeviceStatus.Approved) return $"{d.Name} is not approved.";
        db.DeviceCommands.Add(new DeviceCommand { DeviceId = d.Id, Command = ZkAccessProtocol.OpenDoorCommand(door.Number, door.UnlockSeconds), CreatedBy = by });
        await db.SaveChangesAsync(ct);
        log.LogInformation("Remote open of {Door} queued by {By}", door.Name, by);
        return null;
    }

    /// <summary>Normal, lock-down or emergency open for one door (or every door when <paramref name="doorId"/> is null).</summary>
    public async Task<int> SetModeAsync(long? doorId, DoorMode mode, string by, CancellationToken ct)
    {
        var doors = await db.AccessDoors.Include(x => x.Device)
            .Where(x => (doorId == null || x.Id == doorId) && x.Device!.Status == DeviceStatus.Approved).ToListAsync(ct);
        foreach (var door in doors)
        {
            door.Mode = mode;
            door.UpdatedUtc = DateTime.UtcNow;
            db.DeviceCommands.Add(new DeviceCommand { DeviceId = door.DeviceId, Command = ZkAccessProtocol.DoorModeCommand(door.Number, mode.ToString()), CreatedBy = by });
        }
        await db.SaveChangesAsync(ct);
        log.LogInformation("{Count} door(s) set to {Mode} by {By}", doors.Count, mode, by);
        return doors.Count;
    }

    /// <summary>Called when commands were handed to a device: a waiting rule set becomes "sent".</summary>
    public static Task MarkSentAsync(MiddlewareDbContext db, long deviceId, IReadOnlyCollection<long> commandIds, CancellationToken ct) =>
        db.AccessRuleSyncs.Where(s => s.DeviceId == deviceId && s.State == AccessRuleState.Waiting && s.LastCommandId != null && commandIds.Contains(s.LastCommandId.Value))
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.State, AccessRuleState.Sent).SetProperty(s => s.UpdatedUtc, DateTime.UtcNow), ct);

    /// <summary>Called with each command result: a failed rule command fails the set; the last one confirms it.</summary>
    public static async Task ApplyResultAsync(MiddlewareDbContext db, DeviceCommand cmd, CancellationToken ct)
    {
        if (!ZkAccessProtocol.IsRuleCommand(cmd.Command)) return;
        var sync = await db.AccessRuleSyncs.FirstOrDefaultAsync(s => s.DeviceId == cmd.DeviceId, ct);
        if (sync is null || sync.State is AccessRuleState.Confirmed or AccessRuleState.Outdated) return;
        if (cmd.Status == CommandStatus.Failed)
        {
            sync.State = AccessRuleState.Failed;
            sync.LastError = $"{(cmd.Command.Length > 60 ? cmd.Command[..60] + "…" : cmd.Command)}: {cmd.Result}";
            if (sync.LastError.Length > 500) sync.LastError = sync.LastError[..500];
        }
        else if (cmd.Id == sync.LastCommandId && sync.State != AccessRuleState.Failed)
        {
            sync.State = AccessRuleState.Confirmed;
        }
        sync.UpdatedUtc = DateTime.UtcNow;
    }

    /// <summary>
    /// A user was added, changed, approved or deleted: when access groups exist, the access devices get the new rule set
    /// (a group for "all users" or with this user changes who may open the doors).
    /// </summary>
    public async Task UsersChangedAsync(string by, CancellationToken ct)
    {
        if (!await db.AccessGroups.AnyAsync(ct)) return;
        await MarkOutdatedAsync(ct);
        await SendAsync(null, by, ct);
    }

    /// <summary>
    /// A device was approved or its details changed: keep its doors in step and, if it is an approved Access device
    /// and access groups exist, send it the rules.
    /// </summary>
    public async Task DeviceChangedAsync(long deviceId, string by, CancellationToken ct)
    {
        await EnsureDoorsAsync(ct);
        var d = await db.Devices.AsNoTracking().FirstOrDefaultAsync(x => x.Id == deviceId, ct);
        if (d is null || d.Status != DeviceStatus.Approved || !IsAccessDevice(d) || !await db.AccessGroups.AnyAsync(ct)) return;
        await SendAsync([deviceId], by, ct);
    }

    /// <summary>After any rule change: devices that had the rules now have an old set.</summary>
    public Task MarkOutdatedAsync(CancellationToken ct) =>
        db.AccessRuleSyncs.Where(s => s.State == AccessRuleState.Confirmed)
            .ExecuteUpdateAsync(u => u.SetProperty(s => s.State, AccessRuleState.Outdated).SetProperty(s => s.UpdatedUtc, DateTime.UtcNow), ct);
}
