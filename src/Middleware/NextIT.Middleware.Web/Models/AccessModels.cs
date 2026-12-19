using System.ComponentModel.DataAnnotations;
using NextIT.Adapters.ZKTeco;
using NextIT.Middleware.Core.Entities;

namespace NextIT.Middleware.Web.Models;

public sealed record AccessDeviceRow(Device Device, List<AccessDoor> Doors, AccessRuleSync? Sync);

public sealed class AccessDoorsViewModel
{
    public List<AccessDeviceRow> Devices { get; set; } = [];
    public List<Device> NotApproved { get; set; } = [];
    public int Groups { get; set; }
    public int ActiveAlarms { get; set; }
    public int OfflineAfterSeconds { get; set; }
}

public sealed record AccessGroupRow(AccessGroup Group, string TimeZone, int Doors, int Users);

public sealed class AccessGroupForm
{
    public int? Id { get; set; }

    [Required, StringLength(100)]
    public string Name { get; set; } = "";

    [Range(1, 50)]
    public int TimeZoneId { get; set; }

    public bool AllDoors { get; set; }
    public bool AllUsers { get; set; }
    public List<long> DoorIds { get; set; } = [];
    public List<long> UserIds { get; set; } = [];

    // For the page
    public List<AccessTimeZone> Zones { get; set; } = [];
    public List<(AccessDoor Door, string Device)> Doors { get; set; } = [];
    public List<BridgeUser> Users { get; set; } = [];
}

public sealed class AccessScheduleViewModel
{
    public List<AccessTimeZone> Zones { get; set; } = [];
    public Dictionary<int, int> GroupsByZone { get; set; } = [];
    public List<AccessHoliday> Holidays { get; set; } = [];
}

public sealed class AccessTimeZoneForm
{
    public int? Id { get; set; }

    [Required, StringLength(100)]
    public string Name { get; set; } = "";

    public string[] From { get; set; } = new string[7];
    public string[] To { get; set; } = new string[7];
    public bool HolidaysApply { get; set; }
}

public sealed record AccessEventRow(AccessEvent Event, string Device, string? Door, string? UserName, long? UserId);

public sealed class AccessEventsViewModel
{
    public List<AccessEventRow> Items { get; set; } = [];
    public List<Device> Devices { get; set; } = [];
    public long? Device { get; set; }
    public bool Alarms { get; set; }
    public string? User { get; set; }
    public int Page { get; set; } = 1;
    public int Total { get; set; }
    public int PageSize { get; set; } = 50;
    public int Unacknowledged { get; set; }
}

public static class AccessDisplay
{
    public static readonly string[] Weekdays = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];

    public static string ModeText(DoorMode m) => m switch { DoorMode.LockedDown => "Locked down", DoorMode.EmergencyOpen => "Emergency open", _ => "Normal" };
    public static string ModeBadge(DoorMode m) => m switch { DoorMode.LockedDown => "bg-dark", DoorMode.EmergencyOpen => "bg-danger", _ => "bg-secondary" };

    public static string SyncText(AccessRuleSync? s) => s?.State switch
    {
        null => "Rules not sent yet",
        AccessRuleState.Outdated => "Rules changed – not sent",
        AccessRuleState.Waiting => "Waiting for device",
        AccessRuleState.Sent => "Sent, waiting for answer",
        AccessRuleState.Confirmed => "Device has the rules",
        AccessRuleState.Failed => "Failed",
        _ => ""
    };

    public static string SyncBadge(AccessRuleSync? s) => s?.State switch
    {
        AccessRuleState.Confirmed => "bg-success",
        AccessRuleState.Failed => "bg-danger",
        AccessRuleState.Waiting or AccessRuleState.Sent => "bg-info",
        _ => "bg-warning"
    };

    public static string Window((string From, string To) d) => d.From.Length == 0 ? "—" : $"{d.From}–{d.To}";

    public static string EventName(AccessEvent e) => ZkAccessProtocol.EventName(e.EventCode);

    public static string EventBadge(AccessEvent e) => e.IsAlarm ? "bg-danger" : e.Granted switch { true => "bg-success", false => "bg-warning", _ => "bg-light-secondary text-dark" };
}
