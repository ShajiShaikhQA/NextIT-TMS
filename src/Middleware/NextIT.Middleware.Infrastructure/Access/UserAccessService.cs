using Microsoft.EntityFrameworkCore;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Persistence;

namespace NextIT.Middleware.Infrastructure.Access;

/// <summary>A group that lets the user through a door, and when.</summary>
public sealed record AccessGrant(int GroupId, string Group, bool ViaAllUsers, AccessTimeZone TimeZone);

/// <summary>One door as seen for one user.</summary>
public sealed record UserDoorAccess(
    AccessDoor Door,
    Device Device,
    List<AccessGrant> Grants,
    /// <summary>The user is stored on the door's device (needed to verify a card, finger, face …).</summary>
    bool UserOnDevice,
    AccessRuleSync? Rules,
    AccessEvent? LastEvent)
{
    public bool Allowed => Grants.Count > 0;
}

public sealed record UserAccessSummary(BridgeUser User, int DoorsAllowed, int DoorsTotal, int Groups);

/// <summary>
/// Who may open which door: works out, from the access groups, each user's doors with the group and time zone
/// that allow them. The same rules Bridge sends to the devices (AccessRuleService.BuildCommandsAsync).
/// </summary>
public sealed class UserAccessService(MiddlewareDbContext db)
{
    private sealed record Rules(List<AccessGroup> Groups, List<AccessDoor> Doors, Dictionary<int, AccessTimeZone> Zones);

    private async Task<Rules> LoadAsync(CancellationToken ct) => new(
        await db.AccessGroups.AsNoTracking().Include(g => g.Doors).Include(g => g.Users).OrderBy(g => g.Name).ToListAsync(ct),
        await db.AccessDoors.AsNoTracking().Include(d => d.Device).Where(d => d.Device!.Status == DeviceStatus.Approved)
            .OrderBy(d => d.Device!.Name).ThenBy(d => d.Number).ToListAsync(ct),
        await db.AccessTimeZones.AsNoTracking().ToDictionaryAsync(z => z.Id, ct));

    /// <summary>The groups that give this user this door. Disabled users get nothing.</summary>
    private static List<AccessGrant> GrantsFor(BridgeUser user, AccessDoor door, Rules r) =>
        user.Status != UserStatus.Active ? [] :
        r.Groups.Where(g => (g.AllDoors || g.Doors.Any(x => x.DoorId == door.Id)) && (g.AllUsers || g.Users.Any(x => x.UserId == user.Id)))
            .Where(g => r.Zones.ContainsKey(g.TimeZoneId))
            .Select(g => new AccessGrant(g.Id, g.Name, g.AllUsers, r.Zones[g.TimeZoneId])).ToList();

    public async Task<List<UserAccessSummary>> SummaryAsync(string? q, CancellationToken ct)
    {
        var r = await LoadAsync(ct);
        var users = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var t = q.Trim();
            users = users.Where(u => u.Name.Contains(t) || u.EmployeeNo.Contains(t) || (u.Department != null && u.Department.Contains(t)));
        }
        return (await users.OrderBy(u => u.Name).Take(500).ToListAsync(ct))
            .Select(u => new UserAccessSummary(u,
                r.Doors.Count(d => GrantsFor(u, d, r).Count > 0),
                r.Doors.Count,
                u.Status != UserStatus.Active ? 0 : r.Groups.Count(g => g.AllUsers || g.Users.Any(x => x.UserId == u.Id))))
            .ToList();
    }

    public async Task<List<UserDoorAccess>> ForUserAsync(BridgeUser user, CancellationToken ct)
    {
        var r = await LoadAsync(ct);
        var onDevices = await db.UserDeviceSyncs.AsNoTracking()
            .Where(s => s.UserId == user.Id && s.State == UserSyncState.Confirmed).Select(s => s.DeviceId).ToListAsync(ct);
        var rules = await db.AccessRuleSyncs.AsNoTracking().ToDictionaryAsync(s => s.DeviceId, ct);
        var lastEvents = await db.AccessEvents.AsNoTracking().Where(e => e.UserPin == user.EmployeeNo)
            .GroupBy(e => new { e.DeviceId, e.DoorNumber })
            .Select(g => g.OrderByDescending(e => e.TimeUtc).First()).ToListAsync(ct);

        return r.Doors.Select(d => new UserDoorAccess(d, d.Device!, GrantsFor(user, d, r), onDevices.Contains(d.DeviceId),
            rules.GetValueOrDefault(d.DeviceId),
            lastEvents.FirstOrDefault(e => e.DeviceId == d.DeviceId && e.DoorNumber == d.Number))).ToList();
    }
}
