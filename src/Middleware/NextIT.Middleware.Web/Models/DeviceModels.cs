using System.ComponentModel.DataAnnotations;
using System.Net;
using Microsoft.AspNetCore.Html;
using NextIT.Middleware.Core.Entities;
using NextIT.Middleware.Infrastructure.Notifications;

using static NextIT.Middleware.Web.Localization.Texts;

namespace NextIT.Middleware.Web.Models;

public sealed class DeviceListViewModel
{
    /// <summary>all, pending, approved, blocked, online, offline</summary>
    public string Status { get; set; } = "all";
    public string? Q { get; set; }
    public List<Device> Items { get; set; } = [];
    public Dictionary<long, int> PunchesToday { get; set; } = [];
    /// <summary>Bridge users confirmed on each device.</summary>
    public Dictionary<long, int> UsersOnDevice { get; set; } = [];
    public Dictionary<string, int> Counts { get; set; } = [];
    public int OfflineAfterSeconds { get; set; }
}

public sealed record DeviceUserRow(long UserId, string EmployeeNo, string Name, UserSyncState State, DateTime UpdatedUtc);

public sealed class DeviceEditForm
{
    [Required, StringLength(100)]
    public string Name { get; set; } = "";

    [StringLength(100)]
    public string? NameAr { get; set; }

    [StringLength(120)]
    public string? Location { get; set; }

    [StringLength(120)]
    public string? LocationAr { get; set; }

    [Required, StringLength(64)]
    public string TimeZone { get; set; } = "Asia/Qatar";

    /// <summary>In, Out, InOut, Enroll or Access (see <see cref="NextIT.Middleware.Core.Devices.DeviceKinds"/>).</summary>
    [Required]
    public string Kind { get; set; } = "InOut";

    /// <summary>Readers of an Access Control device: In, Out or InOut.</summary>
    public string Direction { get; set; } = "InOut";

    public bool IsSimulated { get; set; }

    public static DeviceEditForm From(Device d) => new()
    {
        Name = d.Name, NameAr = d.NameAr, Location = d.Location, LocationAr = d.LocationAr, TimeZone = d.TimeZone, Kind = NextIT.Middleware.Core.Devices.DeviceKinds.Of(d.DeviceType, d.Direction),
        Direction = d.Direction, IsSimulated = d.IsSimulated
    };
}

public sealed record RawUploadRow(long Id, string Kind, DateTime ReceivedUtc, int Length);

public sealed class DeviceDetailViewModel
{
    public Device Device { get; set; } = new();
    public DeviceEditForm Form { get; set; } = new();
    public List<DeviceStatusChange> History { get; set; } = [];
    public List<DevicePunch> RecentPunches { get; set; } = [];
    public List<DeviceCommand> Commands { get; set; } = [];
    public List<RawUploadRow> RawUploads { get; set; } = [];
    public int TotalPunches { get; set; }
    public int TotalPhotos { get; set; }
    public List<DeviceUserRow> Users { get; set; } = [];
    public int OfflineAfterSeconds { get; set; }
}

public sealed class PunchFilter
{
    public long? Device { get; set; }
    public string? User { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public int Page { get; set; } = 1;
}

public sealed record PunchRow(DevicePunch Punch, string DeviceName, long? PhotoId);

public sealed class PunchListViewModel
{
    public PunchFilter Filter { get; set; } = new();
    public List<PunchRow> Items { get; set; } = [];
    public int Total { get; set; }
    public int PageSize { get; set; }
    public List<(long Id, string Name)> Devices { get; set; } = [];
}

public sealed class NotificationListViewModel
{
    public bool UnreadOnly { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; }
    public int Total { get; set; }
    public List<NotificationItem> Items { get; set; } = [];
}

public static class Display
{
    /// <summary>
    /// An &lt;option&gt; with "selected" only when <paramref name="selected"/> is true. Written as raw HTML because
    /// the option tag helper would otherwise print selected="False", which browsers treat as selected.
    /// </summary>
    public static IHtmlContent Option(string value, string text, bool selected) =>
        new HtmlString($"<option value=\"{WebUtility.HtmlEncode(value)}\"{(selected ? " selected" : "")}>{WebUtility.HtmlEncode(text)}</option>");

    /// <summary>"just now", "5 min ago", "3 h ago", "2 days ago".</summary>
    public static string Ago(DateTime? utc)
    {
        if (utc is null) return T("never");
        var d = DateTime.UtcNow - utc.Value;
        if (d.TotalSeconds < 45) return T("just now");
        if (d.TotalMinutes < 60) return T("{0} min ago", (int)d.TotalMinutes);
        if (d.TotalHours < 24) return T("{0} h ago", (int)d.TotalHours);
        return (int)d.TotalDays == 1 ? T("1 day ago") : T("{0} days ago", (int)d.TotalDays);
    }

    public static string Local(DateTime? utc, string format = "yyyy-MM-dd HH:mm:ss") => utc is null ? "–" : utc.Value.ToLocalTime().ToString(format);

    public static string StatusBadge(DeviceStatus s) => s switch
    {
        DeviceStatus.Approved => "bg-light-success",
        DeviceStatus.Blocked => "bg-light-danger",
        _ => "bg-light-warning"
    };

    /// <summary>
    /// Connection as people should see it: "Online" only while the last contact is recent, even if the
    /// Gateway's watchdog has not marked the device offline yet (or is not running).
    /// </summary>
    public static ConnectionState Effective(Device d, int offlineAfterSeconds) =>
        d.Connection == ConnectionState.Online && (d.LastSeenUtc is null || d.LastSeenUtc < DateTime.UtcNow.AddSeconds(-offlineAfterSeconds))
            ? ConnectionState.Offline
            : d.Connection;

    public static string ConnectionDot(ConnectionState c) => c switch
    {
        ConnectionState.Online => "on",
        ConnectionState.NeverConnected => "never",
        _ => ""
    };

    public static string DirectionText(string direction) => direction switch
    {
        "In" => T("In only"),
        "Out" => T("Out only"),
        _ => T("In and out")
    };

    public static string ConnectionText(ConnectionState c) => c switch
    {
        ConnectionState.Online => T("Online"),
        ConnectionState.Offline => T("Offline"),
        _ => T("Never connected")
    };

    public static string CommandBadge(CommandStatus s) => s switch
    {
        CommandStatus.Succeeded => "bg-light-success",
        CommandStatus.Failed => "bg-light-danger",
        CommandStatus.Sent => "bg-light-info",
        CommandStatus.Cancelled => "bg-light-secondary",
        _ => "bg-light-warning"
    };
}
