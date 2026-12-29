using System.ComponentModel.DataAnnotations;
using NextIT.Adapters.ZKTeco;
using NextIT.Middleware.Core.Entities;

using static NextIT.Middleware.Web.Localization.Texts;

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

    [StringLength(100)]
    public string? NameAr { get; set; }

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

    [StringLength(100)]
    public string? NameAr { get; set; }

    public string[] From { get; set; } = new string[7];
    public string[] To { get; set; } = new string[7];
    public bool HolidaysApply { get; set; }
}

public sealed class UserAccessViewModel
{
    public BridgeUser User { get; set; } = new();
    public List<NextIT.Middleware.Infrastructure.Access.UserDoorAccess> Doors { get; set; } = [];
    public List<AccessGroup> MemberOf { get; set; } = [];
    public List<AccessGroup> CanJoin { get; set; } = [];
    public List<AccessEvent> Events { get; set; } = [];
    public Dictionary<long, string> DeviceNames { get; set; } = [];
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

    /// <summary>Weekday name (0 = Sunday) in the page language.</summary>
    public static string Day(int i) => T(Weekdays[i]);

    public static string ModeText(DoorMode m) => m switch { DoorMode.LockedDown => T("Locked down"), DoorMode.EmergencyOpen => T("Emergency open"), _ => T("Normal") };
    public static string ModeBadge(DoorMode m) => m switch { DoorMode.LockedDown => "bg-dark", DoorMode.EmergencyOpen => "bg-danger", _ => "bg-secondary" };

    public static string SyncText(AccessRuleSync? s) => s?.State switch
    {
        null => T("Rules not sent yet"),
        AccessRuleState.Outdated => T("Rules changed – not sent"),
        AccessRuleState.Waiting => T("Waiting for device"),
        AccessRuleState.Sent => T("Sent, waiting for answer"),
        AccessRuleState.Confirmed => T("Device has the rules"),
        AccessRuleState.Failed => T("Failed"),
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

    /// <summary>Short text for a time zone: "Sun–Thu 07:00–19:00", "Every day 00:00–23:59", or day by day.</summary>
    public static string ZoneSummary(AccessTimeZone z)
    {
        var days = NextIT.Middleware.Infrastructure.Access.AccessRuleService.ParseDays(z.Days);
        var open = days.Select((d, i) => (d, i)).Where(x => x.d.From.Length > 0).ToList();
        string text;
        if (open.Count == 0) text = T("never");
        else if (open.Select(x => x.d).Distinct().Count() == 1)
        {
            var w = Window(open[0].d);
            var idx = open.Select(x => x.i).ToList();
            var run = idx.Last() - idx.First() + 1 == idx.Count;
            text = open.Count == 7 ? T("Every day {0}", w) : run ? $"{Day(idx.First())}–{Day(idx.Last())} {w}" : $"{string.Join(", ", idx.Select(Day))} {w}";
        }
        else text = string.Join(", ", open.Select(x => $"{Day(x.i)} {Window(x.d)}"));
        return z.HolidaysApply ? text + " · " + T("closed on holidays") : text;
    }

    public static string EventName(AccessEvent e) => ZkAccessProtocol.EventName(e.EventCode);

    public static string EventBadge(AccessEvent e) => e.IsAlarm ? "bg-danger" : e.Granted switch { true => "bg-success", false => "bg-warning", _ => "bg-light-secondary text-dark" };
}
