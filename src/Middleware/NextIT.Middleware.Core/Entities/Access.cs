namespace NextIT.Middleware.Core.Entities;

/// <summary>
/// When access is allowed: one time window per weekday (Sunday … Saturday). Table ACC_TimeZones.
/// The Id is also the time zone number sent to devices (ZKTeco TimezoneId).
/// </summary>
public class AccessTimeZone
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Arabic name, shown when the page is in Arabic (empty = the English name).</summary>
    public string? NameAr { get; set; }

    /// <summary>Seven windows Sunday…Saturday, "HH:mm-HH:mm" or "" (no access that day), joined with '|'.</summary>
    public string Days { get; set; } = "";

    /// <summary>On holidays this time zone gives no access.</summary>
    public bool HolidaysApply { get; set; }

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedUtc { get; set; }
}

/// <summary>A day without access for time zones that apply holidays. Table ACC_Holidays.</summary>
public class AccessHoliday
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Arabic name, shown when the page is in Arabic (empty = the English name).</summary>
    public string? NameAr { get; set; }
}

public enum DoorMode { Normal = 0, LockedDown = 1, EmergencyOpen = 2 }

/// <summary>A door (lock + sensor) of an access-control device; inBio / C3 panels have 1, 2 or 4. Table ACC_Doors.</summary>
public class AccessDoor
{
    public long Id { get; set; }
    public long DeviceId { get; set; }
    public Device? Device { get; set; }

    /// <summary>Door number on the device, 1–4.</summary>
    public int Number { get; set; }

    public string Name { get; set; } = "";
    /// <summary>Arabic name, shown when the page is in Arabic (empty = the English name).</summary>
    public string? NameAr { get; set; }

    /// <summary>True when an Admin renamed the door; otherwise the name follows the device name.</summary>
    public bool CustomName { get; set; }

    public DoorMode Mode { get; set; } = DoorMode.Normal;

    /// <summary>Seconds the lock stays released after access is granted.</summary>
    public int UnlockSeconds { get; set; } = 5;

    /// <summary>Seconds the door may stay open before a "held open" alarm.</summary>
    public int HeldOpenSeconds { get; set; } = 15;

    public DateTime? UpdatedUtc { get; set; }
}

/// <summary>Who may open which doors, and when. Table ACC_Groups (+ ACC_GroupDoors, ACC_GroupUsers).</summary>
public class AccessGroup
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Arabic name, shown when the page is in Arabic (empty = the English name).</summary>
    public string? NameAr { get; set; }
    public int TimeZoneId { get; set; }
    public AccessTimeZone? TimeZone { get; set; }

    /// <summary>Every door, present and future.</summary>
    public bool AllDoors { get; set; }

    /// <summary>Every active user, present and future.</summary>
    public bool AllUsers { get; set; }

    public List<AccessGroupDoor> Doors { get; set; } = [];
    public List<AccessGroupUser> Users { get; set; } = [];
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedUtc { get; set; }
}

public class AccessGroupDoor
{
    public int GroupId { get; set; }
    public long DoorId { get; set; }
}

public class AccessGroupUser
{
    public int GroupId { get; set; }
    public long UserId { get; set; }
}

public enum AccessRuleState { Outdated = 0, Waiting = 1, Sent = 2, Confirmed = 3, Failed = 4 }

/// <summary>Whether a device has the current access rules. Table ACC_RuleSync (one row per access device).</summary>
public class AccessRuleSync
{
    public long DeviceId { get; set; }
    public AccessRuleState State { get; set; }

    /// <summary>The last command of the rule set; its result decides Confirmed / Failed.</summary>
    public long? LastCommandId { get; set; }

    public int CommandCount { get; set; }
    public string? LastError { get; set; }
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// A door event from an access device (ZKTeco "rtlog"): access granted or denied, door opened / closed,
/// alarms (forced open, held open, duress, anti-passback …). Table ACC_Events.
/// </summary>
public class AccessEvent
{
    public long Id { get; set; }
    public long DeviceId { get; set; }
    public long? RawLogId { get; set; }

    /// <summary>Door number on the device (0 = the device itself).</summary>
    public int DoorNumber { get; set; }

    /// <summary>User ID (PIN), or "" when no user is involved.</summary>
    public string UserPin { get; set; } = "";

    /// <summary>Device clock time.</summary>
    public DateTime TimeLocal { get; set; }

    public DateTime TimeUtc { get; set; }

    /// <summary>ZKTeco event code; see the adapter for names.</summary>
    public int EventCode { get; set; }

    public bool? Granted { get; set; }
    public bool IsAlarm { get; set; }

    /// <summary>"In", "Out" or null.</summary>
    public string? Direction { get; set; }

    public int? VerifyMode { get; set; }
    public string? AcknowledgedBy { get; set; }
    public DateTime? AcknowledgedUtc { get; set; }
    public DateTime ReceivedUtc { get; set; } = DateTime.UtcNow;
}
